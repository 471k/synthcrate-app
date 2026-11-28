using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.AudioCost;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>Risk-areas P7 against a real database: admin-only access, metering from seeded rows, and the budget job.</summary>
[Collection("Database")]
public class AudioCostEndpointTests(DatabaseFixture fixture)
{
    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e => e.MapAudioCostEndpoints(), services => services.AddOptions<AudioCostOptions>());

    [Theory]
    [InlineData("/api/v1/platform/audio-cost/estimate?trackCount=10&averageOriginalMb=40&renditionKbps=128&averageTrackSeconds=180&monthlyPlays=1000&listenFraction=0.5")]
    [InlineData("/api/v1/platform/audio-cost/metering")]
    [InlineData("/api/v1/platform/audio-cost/status")]
    public async Task AudioCostRoutes_AreAdminOnly(string url)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "creator"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "admin"))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheEstimate_EchoesItsInputs_AndRejectsBadRenditions()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");
        AudioCostEstimateResponse e = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get,
            "/api/v1/platform/audio-cost/estimate?trackCount=1000&averageOriginalMb=50&renditionKbps=128,320&averageTrackSeconds=200&monthlyPlays=1000000&listenFraction=0.5&newTracksPerMonth=100&transcodeRealtimeFactor=0.1",
            admin)).Content.ReadFromJsonAsync<AudioCostEstimateResponse>())!;
        e.TotalUsd.Should().Be(0.768m);
        e.Inputs["renditionCount"].Should().Be(2m);
        e.Rates.RatesVerifiedOn.Should().Be("2026-11-24");

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/audio-cost/estimate?renditionKbps=abc", admin))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Metering_MatchesTheSeededRows()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            for (int i = 0; i < 2; i++)
            {
                Release release = new(artist.Id, "R", CatalogSeed.Unique("rel"));
                Track track = new(release.Id, artist.Id, "T", CatalogSeed.Unique("trk"), null);
                track.AttachOriginal($"audio/original/{track.Id:N}/x.flac", "audio/flac", 7_000_000_000L + i, false, DateTime.UtcNow);
                db.Releases.Add(release);
                db.Tracks.Add(track);
            }
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        AudioCostMeteringResponse m = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/audio-cost/metering",
            ApiTestHost.Token(Guid.NewGuid(), "admin"))).Content.ReadFromJsonAsync<AudioCostMeteringResponse>())!;
        CreatorStorageResponse mine = m.TopCreators.Single(c => c.ArtistId == artist.Id);
        mine.StoredBytes.Should().Be(14_000_000_001L);
        mine.Tracks.Should().Be(2);
        m.TotalStoredBytes.Should().BeGreaterThanOrEqualTo(14_000_000_001L);
        m.ServedNote.Should().StartWith("Estimate");
    }

    [Fact]
    public async Task TheBudgetJob_LogsOneLine_SetsTheGauge_AndRaisesNothingWithoutABudget()
    {
        IDistributedCache cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using AudioCostMetrics metrics = new();
        CapturingLogger<AudioCostBudgetJob> log = new();

        await using (AppDbContext db = fixture.CreateDbContext())
            await new AudioCostBudgetJob(db, cache, metrics, Options.Create(new AudioCostOptions()), TimeProvider.System, log).RunAsync();

        log.Messages.Should().ContainSingle().Which.Should().Contain("budget unset").And.Contain("alert False");
        AudioCostStatusResponse status = (await AudioCostStatusStore.ReadAsync(cache, default))!;
        status.Alert.Should().BeFalse();
        status.MonthlyBudgetUsd.Should().BeNull();
        metrics.Latest.Should().Be((double)status.MonthToDateEstimateUsd!.Value);

        // With a tiny budget the banner flag is raised (and still nothing is paused: the job only reports).
        await using (AppDbContext db = fixture.CreateDbContext())
            await new AudioCostBudgetJob(db, cache, metrics, Options.Create(new AudioCostOptions { MonthlyBudgetUsd = 0.000001m, AlertThresholdPercent = 1 }),
                TimeProvider.System, log).RunAsync();
        AudioCostStatusResponse alerting = (await AudioCostStatusStore.ReadAsync(cache, default))!;
        alerting.Alert.Should().Be(alerting.MonthToDateEstimateUsd > 0m);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
