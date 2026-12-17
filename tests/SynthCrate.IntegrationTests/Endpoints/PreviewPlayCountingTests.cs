using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Plays;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D60 P4 against the real endpoints and database, with ingestion on in the test host (production keeps it off,
/// <c>Plays:IngestionEnabled</c>): the player's flow (preview link, then start with source Web, then complete with the
/// measured time) writes one <c>PlayEvent</c> holding hashed identifiers only, and a second complete with the same
/// client event id writes nothing more. The preview link carries the live <c>MinListenSeconds</c>.
/// </summary>
[Collection("Database")]
public class PreviewPlayCountingTests(DatabaseFixture fixture)
{
    private readonly InMemoryAudioStorage _audio = new();

    private static PlayOptions Enabled() => new()
    {
        IngestionEnabled = true,
        TokenKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        HashPepper = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        MinListenSeconds = 1,
        TimingToleranceSeconds = 600,
    };

    [Fact]
    public async Task APreviewPlay_WritesOnePlayEvent_WithHashedDataOnly_AndARepeatedCompleteIsIdempotent()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track seeded) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == seeded.Id);
            string key = AudioKeys.Preview(t.Id);
            _audio.Put(key, [1, 2, 3]);
            t.AttachPreview(key, 3, 40_000, 120_000, 128, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        PlayOptions plays = Enabled();
        using IHost host = await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapPreviewEndpoints();
            e.MapPlayEndpoints();
        }, services =>
        {
            services.AddSingleton<IAudioStorage>(_audio);
            services.AddSingleton(Options.Create(plays));
            services.AddScoped<IPlayClientContext, HttpPlayClientContext>();
            services.AddSingleton<IPlayTokenReplayStore>(new InMemoryPlayTokenReplayStore());
        });
        using HttpClient client = host.GetTestServer().CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0");

        TrackPreviewResponse preview = (await client.GetFromJsonAsync<TrackPreviewResponse>($"/api/v1/tracks/{seeded.Slug}/preview"))!;
        preview.MinListenMs.Should().Be(1000, "the link carries the live Plays:MinListenSeconds");

        // Exactly what the player sends (playsApi.startPlay / completePlay).
        using HttpResponseMessage started = await client.PostAsJsonAsync("/api/v1/plays/start", new { trackId = seeded.Id, source = "Web" });
        started.StatusCode.Should().Be(HttpStatusCode.OK);
        string token = (await started.Content.ReadFromJsonAsync<StartPlayResponse>())!.PlayToken;
        Guid clientEventId = Guid.NewGuid();
        object complete = new { playToken = token, listenedMs = preview.MinListenMs, clientEventId };

        (await client.PostAsJsonAsync("/api/v1/plays/complete", complete)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await client.PostAsJsonAsync("/api/v1/plays/complete", complete)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        await using AppDbContext check = fixture.CreateDbContext();
        PlayEvent play = await check.PlayEvents.SingleAsync(e => e.TrackId == seeded.Id);
        play.Source.Should().Be(PlaySource.Web);
        play.ClientEventId.Should().Be(clientEventId);
        play.IpPrefixHash.Should().HaveLength(64).And.NotContain(".").And.NotContain(":");
        play.DeviceHash.Should().HaveLength(64).And.NotBe(play.IpPrefixHash);
    }
}
