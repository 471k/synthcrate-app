using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// UX2 against a real database: the catalog front page's two new anonymous reads. <c>GET /api/v1/tracks</c> lists the
/// newest publicly visible tracks; <c>GET /api/v1/genres</c> lists the genres with enough visible tracks to be indexed.
/// The database is shared across the collection, so each test seeds rows with far-future publish dates or unique
/// names and asserts on its own rows.
/// </summary>
[Collection("Database")]
public class PublicCatalogHomeEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Far = new(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCatalogEndpoints();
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

    private async Task<Track> PublishedAsync(Artist artist, DateTime publishedAt, Guid? genreId = null)
    {
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await MutateAsync(async db =>
        {
            Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
            db.Entry(row).Property(t => t.PublishedAt).CurrentValue = publishedAt;
            if (genreId is not null) row.Edit(row.Title, genreId, null, DateTime.UtcNow);
        });
        return track;
    }

    [Fact]
    public async Task LatestTracks_IsAnonymous_NewestFirst_AndListsOnlyVisibleTracks()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track older = await PublishedAsync(artist, Far.AddMinutes(1));
        Track newer = await PublishedAsync(artist, Far.AddMinutes(2));
        Track softDeleted = await PublishedAsync(artist, Far.AddMinutes(3));
        Track takenDown = await PublishedAsync(artist, Far.AddMinutes(4));
        Track bySuspended = await PublishedAsync(suspended, Far.AddMinutes(5));
        (_, Track draft) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        (_, Track onDraftRelease) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false);
        await MutateAsync(async db =>
        {
            (await db.Tracks.SingleAsync(t => t.Id == softDeleted.Id)).DeletedAt = DateTime.UtcNow;
            (await db.Tracks.SingleAsync(t => t.Id == takenDown.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
            (await db.Artists.SingleAsync(a => a.Id == suspended.Id)).Suspend("x", DateTime.UtcNow);
        });
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/v1/tracks?pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        PublicTrackListResponse body = (await response.Content.ReadFromJsonAsync<PublicTrackListResponse>())!;
        List<Guid> ids = body.Tracks.Select(t => t.Id).ToList();

        ids.Should().Contain([older.Id, newer.Id]);
        ids.IndexOf(newer.Id).Should().BeLessThan(ids.IndexOf(older.Id), "newest first");
        ids.Should().NotContain([softDeleted.Id, takenDown.Id, bySuspended.Id, draft.Id, onDraftRelease.Id]);
        body.Tracks.Single(t => t.Id == newer.Id).GeneratorName.Should().Be("Suno");
    }

    [Fact]
    public async Task LatestTracks_DefaultsToTwelve_AndRejectsAPageSizeOutsideOneToFifty()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        for (int i = 0; i < 13; i++) await PublishedAsync(artist, Far.AddDays(1).AddMinutes(i));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicTrackListResponse body = (await client.GetFromJsonAsync<PublicTrackListResponse>("/api/v1/tracks"))!;
        body.Tracks.Should().HaveCount(12);
        // The app answers validation failures with 422 (ValidationExceptionHandler), as every other public read does.
        (await client.GetAsync("/api/v1/tracks?pageSize=0")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?pageSize=51")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task GenreList_ListsOnlyGenresAtTheIndexThreshold_OrderedByName()
    {
        string prefix = $"Home {Guid.NewGuid():N}"[..20];
        Genre beta = new($"{prefix} Beta", CatalogSeed.Unique("beta"));
        Genre alpha = new($"{prefix} Alpha", CatalogSeed.Unique("alpha"));
        Genre thin = new($"{prefix} Thin", CatalogSeed.Unique("thin"));
        Genre allHidden = new($"{prefix} Hidden", CatalogSeed.Unique("hidden"));
        await MutateAsync(db => { db.Genres.AddRange(beta, alpha, thin, allHidden); return Task.CompletedTask; });

        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        foreach (Genre g in new[] { alpha, beta })
            for (int i = 0; i < 3; i++) await PublishedAsync(artist, Far, g.Id);
        for (int i = 0; i < 2; i++) await PublishedAsync(artist, Far, thin.Id);
        List<Track> hidden = [];
        for (int i = 0; i < 3; i++) hidden.Add(await PublishedAsync(artist, Far, allHidden.Id));
        await MutateAsync(async db =>
        {
            foreach (Track t in hidden) (await db.Tracks.SingleAsync(x => x.Id == t.Id)).Hide("x", DateTime.UtcNow);
        });
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/v1/genres");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        PublicGenreListResponse body = (await response.Content.ReadFromJsonAsync<PublicGenreListResponse>())!;
        List<string> mine = body.Genres.Where(g => g.Name.StartsWith(prefix, StringComparison.Ordinal)).Select(g => g.Slug).ToList();

        mine.Should().Equal(alpha.Slug, beta.Slug);
    }

    [Fact]
    public async Task BothReads_AreAnonymous_AndCarryThePublicReadRateLimit()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        RouteEndpoint Of(string pattern) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("GET"));

        foreach (string pattern in new[] { "/api/v1/tracks", "/api/v1/genres" })
        {
            RouteEndpoint endpoint = Of(pattern);
            endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("public-read", pattern);
            endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().NotBeNull(pattern);
        }
    }
}
