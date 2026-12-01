using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D18 P3 (CV6): a release's cover shows on its public page, its tracks' pages and rows, its creator's release list, the
/// SEO payloads (og:image and JSON-LD image) and the embed card; a release that isn't publicly visible never exposes
/// its cover through any of them. The cache is the real distributed one, so the "set a cover, read again" test proves
/// the invalidation (CV7) and not just the mapping.
/// </summary>
[Collection("Database")]
public class ReleaseCoverPublicPayloadTests(DatabaseFixture fixture)
{
    private const string Site = "https://synthcrate.test";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0, 0, 0, 0, 0];

    private async Task<(IHost Host, InMemoryR2Service R2)> StartAsync()
    {
        InMemoryR2Service r2 = new(rejectAudioKeys: true);
        IHost host = await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCatalogEndpoints();
            e.MapSeoEndpoints();
            e.MapCreatorCatalogEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns(Site);
            services.AddSingleton(settings);
            services.AddScoped<ICatalogCache, DistributedCatalogCache>();
            services.AddScoped<CatalogChangeEffects>();
            services.AddSingleton<IR2Service>(r2);
            services.AddOptions<SeoOptions>();
            services.AddOptions<ReleaseCoverOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, r2);
    }

    private async Task<(Artist Artist, Release Release, Track Track, string CoverUrl)> SeedWithCoverAsync(bool publishRelease = true)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: publishRelease);
        string key = ReleaseCoverKeys.Final(release.Id, "jpg");
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Releases.SingleAsync(r => r.Id == release.Id)).SetCover(key, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return (artist, release, track, $"https://cdn.test/{key}");
    }

    [Fact]
    public async Task AVisibleReleasesCover_ShowsOnEveryPublicSurface()
    {
        (Artist artist, Release release, Track track, string cover) = await SeedWithCoverAsync();
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{release.Slug}"))!.CoverUrl.Should().Be(cover);
        (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{track.Slug}"))!.CoverUrl.Should().Be(cover);

        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{artist.Slug}"))!;
        creator.Releases.Single().CoverUrl.Should().Be(cover);
        creator.Tracks.Single().CoverUrl.Should().Be(cover);

        PublicTrackListResponse list = (await client.GetFromJsonAsync<PublicTrackListResponse>("/api/v1/tracks?page=1&pageSize=50"))!;
        list.Tracks.Should().Contain(t => t.Id == track.Id && t.CoverUrl == cover);

        SeoPayloadResponse releaseSeo = (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/release/{release.Slug}"))!;
        releaseSeo.Og.Image.Should().Be(cover);
        releaseSeo.JsonLd.Should().Contain($"\"image\":\"{cover}\"");
        SeoPayloadResponse trackSeo = (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/track/{track.Slug}"))!;
        trackSeo.Og.Image.Should().Be(cover);
        trackSeo.JsonLd.Should().Contain($"\"image\":\"{cover}\"");

        string embed = await client.GetStringAsync($"/api/v1/public/embed/track/{track.Slug}");
        embed.Should().Contain($"<img src=\"{cover}\"").And.Contain("alt=\"Cover of Seed Track\"");
    }

    [Fact]
    public async Task WithoutACover_PayloadsCarryNull_AndSeoFallsBackToTheSiteImage()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{release.Slug}"))!.CoverUrl.Should().BeNull();
        (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{track.Slug}"))!.CoverUrl.Should().BeNull();
        (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/track/{track.Slug}"))!.Og.Image.Should().Be($"{Site}/og-image.png");
        string embed = await client.GetStringAsync($"/api/v1/public/embed/track/{track.Slug}");
        embed.Should().NotContain("<img");
    }

    [Fact]
    public async Task AHiddenReleasesCover_NeverAppearsOnItsTracksOrItsCreatorsPage()
    {
        // The release is a draft while its track is published: the track isn't publicly visible, and neither is the cover.
        (Artist artist, _, Track track, string cover) = await SeedWithCoverAsync(publishRelease: false);
        Artist sameCreator = artist;
        (Release visibleRelease, _) = await CatalogSeed.PublishedTrackAsync(fixture, sameCreator); // keeps the creator page non-empty
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        string creatorJson = await client.GetStringAsync($"/api/v1/creators/{artist.Slug}");
        creatorJson.Should().NotContain(cover);
        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{artist.Slug}"))!;
        creator.Releases.Should().ContainSingle().Which.Id.Should().Be(visibleRelease.Id);
        string list = await client.GetStringAsync("/api/v1/tracks?page=1&pageSize=50");
        list.Should().NotContain(cover);
    }

    [Fact]
    public async Task ACoverSetThroughTheApi_ShowsOnTheNextPublicRead_DespiteTheCachedPayload()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        // Prime the caches with the cover-less payloads.
        (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/release/{release.Slug}"))!.Og.Image.Should().Be($"{Site}/og-image.png");
        (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/track/{track.Slug}"))!.Og.Image.Should().Be($"{Site}/og-image.png");

        string token = ApiTestHost.Token(userId, "creator");
        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/releases/{release.Id}/cover/upload", token,
            new StartReleaseCoverUploadRequest("image/png"));
        StartReleaseCoverUploadResponse started = (await start.Content.ReadFromJsonAsync<StartReleaseCoverUploadResponse>())!;
        r2.Put(ReleaseCoverKeys.Incoming(release.Id, started.UploadId), Png);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/releases/{release.Id}/cover/complete", token,
            new CompleteReleaseCoverUploadRequest(started.UploadId))).StatusCode.Should().Be(HttpStatusCode.OK);

        string cover;
        await using (AppDbContext db = fixture.CreateDbContext())
            cover = $"https://cdn.test/{(await db.Releases.SingleAsync(r => r.Id == release.Id)).CoverObjectKey}";
        (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/release/{release.Slug}"))!.Og.Image.Should().Be(cover);
        (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/track/{track.Slug}"))!.Og.Image.Should().Be(cover);
    }
}
