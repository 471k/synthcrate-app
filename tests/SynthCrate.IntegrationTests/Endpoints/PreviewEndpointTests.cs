using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Previews;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Preview P2 (PD141) on the real pipeline and database: the public preview link follows the single visibility rule and
/// the kill switch; the creator link goes through the ownership guard (another user 404, owner 200, admin 200); every link
/// is a short presigned read of a key under audio/preview/, never an original; no link reaches a log line; responses are
/// not cacheable. The 429 is proven with the real limiter in <c>PreviewRateLimitingTests</c>.
/// </summary>
[Collection("Database")]
public class PreviewEndpointTests(DatabaseFixture fixture)
{
    private readonly InMemoryAudioStorage _audio = new();

    private async Task<IHost> StartAsync(bool enabled = true, Action<IServiceCollection>? extra = null, Action<IApplicationBuilder>? pipeline = null) =>
        await ApiTestHost.StartAsync(fixture, e => e.MapPreviewEndpoints(), services =>
        {
            services.AddSingleton<IAudioStorage>(_audio);
            services.Configure<PreviewOptions>(o => o.Enabled = enabled);
            extra?.Invoke(services);
        }, pipeline);

    /// <summary>A published track (in a published release) with a preview, owned by a new creator.</summary>
    private async Task<(Artist Artist, Track Track, string Key)> PublishedWithPreviewAsync(bool publishRelease = true, bool publishTrack = true)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track seeded) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease, publishTrack);
        string key = AudioKeys.Preview(seeded.Id);
        _audio.Put(key, [1, 2, 3]);
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = await db.Tracks.SingleAsync(t => t.Id == seeded.Id);
        typeof(Track).GetProperty(nameof(Track.OriginalObjectKey))!.SetValue(track, $"audio/original/{track.Id:N}/o.wav");
        track.AttachPreview(key, 3, 40_000, 120_000, 128, DateTime.UtcNow);
        track.RecordMeasuredDuration(200_000, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return (artist, track, key);
    }

    private static async Task Change(DatabaseFixture fixture, Guid trackId, Action<Track> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = await db.Tracks.Include(t => t.Release).Include(t => t.Artist).SingleAsync(t => t.Id == trackId);
        change(track);
        await db.SaveChangesAsync();
    }

    // ── Public ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task APublishedTracksPreview_IsAShortPresignedReadOfThePreviewKey_NotCached()
    {
        (_, Track track, string key) = await PublishedWithPreviewAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        DateTime before = DateTime.UtcNow;

        using HttpResponseMessage response = await client.GetAsync($"/api/v1/tracks/{track.Slug}/preview");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        TrackPreviewResponse body = (await response.Content.ReadFromJsonAsync<TrackPreviewResponse>())!;
        body.Url.Should().Contain(key).And.NotContain(AudioKeys.OriginalPrefix);
        (body.StartMs, body.DurationMs, body.TrackDurationMs).Should().Be((40_000, 120_000, 200_000));
        body.MinListenMs.Should().Be(new SynthCrate.Application.Plays.PlayOptions().MinListenSeconds * 1000, "the live plays rule, not a copy");
        body.ExpiresAt.Should().BeCloseTo(before.AddMinutes(5), TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("taken-down")]
    [InlineData("unpublished")]
    [InlineData("release-unpublished")]
    [InlineData("deleted")]
    [InlineData("suspended")]
    public async Task ATrackThePublicCantSee_Answers404(string state)
    {
        (_, Track track, _) = await PublishedWithPreviewAsync(publishRelease: state != "release-unpublished", publishTrack: state != "unpublished");
        await Change(fixture, track.Id, t =>
        {
            switch (state)
            {
                case "hidden": t.Hide("reason", DateTime.UtcNow); break;
                case "taken-down": t.TakeDown(Guid.NewGuid(), DateTime.UtcNow); break;
                case "deleted": t.Delete(DateTime.UtcNow); break;
                case "suspended": t.Artist.Suspend("reason", DateTime.UtcNow); break;
            }
        });
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks/{track.Slug}/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ATrackWithNoPreviewYet_Answers404()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        using HttpResponseMessage none = await client.GetAsync($"/api/v1/tracks/{track.Slug}/preview");
        none.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await none.Content.ReadAsStringAsync()).Should().NotContain("PREVIEWS_OFF", "only the switch hides every control");
    }

    [Fact]
    public async Task TheKillSwitch_TurnsEveryPreviewInto404()
    {
        (Artist artist, Track track, _) = await PublishedWithPreviewAsync();
        using IHost host = await StartAsync(enabled: false);
        using HttpClient client = host.GetTestServer().CreateClient();

        using HttpResponseMessage pub = await client.GetAsync($"/api/v1/tracks/{track.Slug}/preview");
        pub.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await pub.Content.ReadAsStringAsync()).Should().Contain("\"code\":\"PREVIEWS_OFF\"", "the player hides every control at once");
        using HttpResponseMessage mine = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}/preview",
            ApiTestHost.Token(artist.UserId!.Value, "creator"));
        mine.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await mine.Content.ReadAsStringAsync()).Should().Contain("PREVIEWS_OFF");
    }

    [Fact]
    public async Task AnUnknownSlug_Answers404_AMalformedOne422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync("/api/v1/tracks/no-such-track-anywhere/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/tracks/Bad_Slug!/preview")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task NoPreviewLink_EverReachesALogLine()
    {
        (_, Track track, string key) = await PublishedWithPreviewAsync();
        using LogCapture logs = new();
        using IHost host = await StartAsync(extra: logs.AddTo, pipeline: logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks/{track.Slug}/preview")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/tracks/no-such-track-anywhere/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        IReadOnlyList<string> lines = logs.Lines;
        lines.Should().Contain(l => l.Contains("/preview"), "the request log still has the path");
        lines.Should().NotContain(l => l.Contains("audio/") || l.Contains("signed") || l.Contains("r2.test") || l.Contains(key));
    }

    [Fact]
    public async Task ThePublicRoute_IsAnonymous_WithThePreviewRateLimit()
    {
        using IHost host = await StartAsync();
        Endpoint endpoint = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/api/v1/tracks/{slug}/preview");
        endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().NotBeNull();
        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("preview");
    }

    // ── Creator (the mandatory ownership test) ──────────────────────────────

    [Fact]
    public async Task CreatorPreview_AnotherUserGets404_TheOwnerAndAnAdminGet200()
    {
        (Artist owner, Track track, string key) = await PublishedWithPreviewAsync(publishTrack: false);
        Artist other = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/creator/tracks/{track.Id}/preview";

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(other.UserId!.Value, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "listener")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using HttpResponseMessage mine = await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(owner.UserId!.Value, "creator"));
        mine.StatusCode.Should().Be(HttpStatusCode.OK, "a creator hears an unpublished track's preview");
        mine.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await mine.Content.ReadFromJsonAsync<TrackPreviewResponse>())!.Url.Should().Contain(key);

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "admin")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreatorPreview_WithoutAPreview_Answers404()
    {
        Artist owner = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, owner);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}/preview",
            ApiTestHost.Token(owner.UserId!.Value, "creator"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── PD4 still holds ─────────────────────────────────────────────────────

    [Fact]
    public void IAudioStorage_StillHasNoMemberNamedPublic() =>
        typeof(IAudioStorage).GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Should().NotContain(m => m.Name.Contains("Public", StringComparison.OrdinalIgnoreCase));
}
