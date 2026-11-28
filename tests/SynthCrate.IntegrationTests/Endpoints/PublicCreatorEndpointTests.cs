using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using MediatR;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// UX3 against a real database: <c>GET /api/v1/creators/{slug}</c>, the public music creator page (visible tracks
/// and releases only, 404 for a suspended or soft-deleted creator, 301 for an old slug, no portfolio or review
/// fields), and the suspension check added to the old <c>GET /api/v1/public/artists/{slug}</c>.
/// </summary>
[Collection("Database")]
public class PublicCreatorEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Far = new(2099, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapSeoEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns("https://synthcrate.test");
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddSingleton<IR2Service>(new InMemoryR2Service());
            services.AddOptions<SeoOptions>();
            services.AddScoped<SeoPayloadBuilder>();
        });

    private async Task MutateAsync(Func<AppDbContext, Task> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    private async Task<string> SlugAsync(Guid artistId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return (await db.Artists.SingleAsync(a => a.Id == artistId)).Slug!;
    }

    private async Task<Track> PublishedAsync(Artist artist, DateTime publishedAt)
    {
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await MutateAsync(async db =>
        {
            Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
            db.Entry(row).Property(t => t.PublishedAt).CurrentValue = publishedAt;
            Release release = await db.Releases.SingleAsync(r => r.Id == track.ReleaseId);
            db.Entry(release).Property(r => r.PublishedAt).CurrentValue = publishedAt;
        });
        return track;
    }

    [Fact]
    public async Task CreatorPage_IsAnonymous_AndListsOnlyVisibleTracksAndReleases_NewestFirst_Distinct()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track older = await PublishedAsync(artist, Far.AddMinutes(1));
        Track newer = await PublishedAsync(artist, Far.AddMinutes(2));
        Track softDeleted = await PublishedAsync(artist, Far.AddMinutes(3));
        Track takenDown = await PublishedAsync(artist, Far.AddMinutes(4));
        (Release draftTrackRelease, Track draft) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        (Release draftRelease, Track onDraftRelease) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false);
        await MutateAsync(async db =>
        {
            (await db.Tracks.SingleAsync(t => t.Id == softDeleted.Id)).DeletedAt = DateTime.UtcNow;
            (await db.Tracks.SingleAsync(t => t.Id == takenDown.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
        });
        string slug = await SlugAsync(artist.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await client.GetAsync($"/api/v1/creators/{slug}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        PublicCreatorResponse body = (await response.Content.ReadFromJsonAsync<PublicCreatorResponse>())!;

        body.Slug.Should().Be(slug);
        body.Name.Should().Be("Seed Creator");
        body.Tracks.Select(t => t.Id).Should().Equal(newer.Id, older.Id);
        body.Tracks.Select(t => t.Id).Should().OnlyHaveUniqueItems();
        body.Tracks[0].GeneratorName.Should().Be("Suno");
        // Releases: each visible track's release, newest first; a release whose only track is hidden is absent, as are
        // a draft release and a release with only a draft track.
        body.Releases.Select(r => r.Id).Should().Equal(newer.ReleaseId, older.ReleaseId);
        body.Releases.Should().AllSatisfy(r => r.TrackCount.Should().Be(1));
        body.Releases.Select(r => r.Id).Should().NotContain([softDeleted.ReleaseId, takenDown.ReleaseId, draftTrackRelease.Id, draftRelease.Id]);
        body.Tracks.Select(t => t.Id).Should().NotContain([draft.Id, onDraftRelease.Id]);
    }

    [Fact]
    public async Task CreatorPage_CarriesNoPortfolioOrReviewFields()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await PublishedAsync(artist, Far);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        using JsonDocument json = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/creators/{await SlugAsync(artist.Id)}"));
        List<string> names = json.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        names.Should().NotContain(["portfolioImages", "averageRating", "reviewCount", "isOwnProfile"]);
        names.Should().Contain(["tracks", "releases", "socialLinks", "bio"]);
    }

    [Fact]
    public async Task CreatorPage_Is404ForASuspendedOrSoftDeletedCreator_And301ForAnOldSlug()
    {
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Artist deleted = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Artist renamed = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await PublishedAsync(suspended, Far);
        string current = await SlugAsync(renamed.Id);
        // Read the slugs first: the soft-delete query filter hides a deleted creator from later reads.
        string suspendedSlug = await SlugAsync(suspended.Id);
        string deletedSlug = await SlugAsync(deleted.Id);
        await MutateAsync(async db =>
        {
            (await db.Artists.SingleAsync(a => a.Id == suspended.Id)).Suspend("x", DateTime.UtcNow);
            (await db.Artists.SingleAsync(a => a.Id == deleted.Id)).DeletedAt = DateTime.UtcNow;
            db.SlugRedirects.Add(new SlugRedirect(SeoTargetType.Creator, "old-" + current, renamed.Id, DateTime.UtcNow));
        });
        using IHost host = await StartAsync();
        // The test server's client never follows redirects, so the 301 itself is visible.
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/creators/{suspendedSlug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/v1/creators/{deletedSlug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/creators/no-such-creator")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        HttpResponseMessage moved = await client.GetAsync($"/api/v1/creators/old-{current}");
        moved.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        moved.Headers.Location!.OriginalString.Should().Be($"/artist/{current}");
    }

    /// <summary>
    /// The old public artist read (<c>GET /api/v1/public/artists/{slug}</c>) answers 404 exactly when this query
    /// returns null (PublicEndpoints.GetPublicArtist). Mapping all of PublicEndpoints in the test host needs the
    /// geo, currency and billing services it also serves, so the query runs through the host's real MediatR pipeline
    /// against the real database instead.
    /// </summary>
    [Fact]
    public async Task OldPublicArtistRead_IsNullFor404ForASuspendedCreator_AndFoundForAnActiveOne()
    {
        Artist active = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended: true);
        using IHost host = await StartAsync();
        using IServiceScope scope = host.Services.CreateScope();
        ISender sender = scope.ServiceProvider.GetRequiredService<ISender>();

        (await sender.Send(new GetPublicArtistQuery(await SlugAsync(active.Id), null))).Should().NotBeNull();
        (await sender.Send(new GetPublicArtistQuery(await SlugAsync(suspended.Id), null))).Should().BeNull();
    }

    [Fact]
    public async Task CreatorPage_IsAnonymous_AndCarriesThePublicReadRateLimit()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        RouteEndpoint endpoint = source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == "/api/v1/creators/{slug}" && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("GET"));
        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("public-read");
        endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().NotBeNull();
    }
}
