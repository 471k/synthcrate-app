using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Plays;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>Single use for tests (production uses Redis). <c>alwaysFresh</c> lets two requests race to the unique key.</summary>
internal sealed class InMemoryPlayTokenReplayStore(bool alwaysFresh = false) : IPlayTokenReplayStore
{
    private readonly ConcurrentDictionary<Guid, byte> _seen = new();

    public Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct) =>
        Task.FromResult(alwaysFresh || _seen.TryAdd(tokenId, 0));
}

/// <summary>
/// Risk-areas P4 against a real database: the two-step play flow, replay and idempotency, the ingestion switch,
/// ownership of creator statistics, chart reads filtered on read, the sweep/aggregation/chart SQL on MySQL, the
/// rebuild after a takedown, staff picks, and the rate-limit policy on the play routes.
/// </summary>
[Collection("Database")]
public class PlayEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static PlayOptions Enabled() => new()
    {
        IngestionEnabled = true,
        TokenKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        HashPepper = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        MinListenSeconds = 0,
        TimingToleranceSeconds = 600,
    };

    private async Task<IHost> StartAsync(PlayOptions? options = null, IPlayTokenReplayStore? store = null) =>
        await ApiTestHost.StartAsync(fixture, e => e.MapPlayEndpoints(), services =>
        {
            services.AddSingleton(Options.Create(options ?? Enabled()));
            services.AddScoped<IPlayClientContext, HttpPlayClientContext>();
            services.AddSingleton(store ?? new InMemoryPlayTokenReplayStore());
        });

    private async Task<Track> VisibleTrackAsync(Guid? creatorUserId = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, creatorUserId ?? Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return track;
    }

    private async Task<int> PlayCountAsync(Guid trackId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.PlayEvents.CountAsync(e => e.TrackId == trackId);
    }

    private static async Task<string> StartPlayAsync(HttpClient client, Guid trackId)
    {
        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/plays/start", null, new StartPlayRequest(trackId));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<StartPlayResponse>())!.PlayToken;
    }

    private static Task<HttpResponseMessage> CompleteAsync(HttpClient client, string token, Guid eventId, int listenedMs = 40_000) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/plays/complete", null, new CompletePlayRequest(token, listenedMs, eventId));

    [Fact]
    public async Task Start_ForAHiddenTrack_Is404_AndWritesNothing()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track draft) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/plays/start", null, new StartPlayRequest(draft.Id));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PlayCountAsync(draft.Id)).Should().Be(0);
    }

    [Fact]
    public async Task StartThenComplete_WritesExactlyOneRow_WithHashedIdentifiersOnly()
    {
        Track track = await VisibleTrackAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0");

        string token = await StartPlayAsync(client, track.Id);
        (await PlayCountAsync(track.Id)).Should().Be(0, "start writes nothing");
        HttpResponseMessage response = await CompleteAsync(client, token, Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        await using AppDbContext db = fixture.CreateDbContext();
        PlayEvent play = await db.PlayEvents.SingleAsync(e => e.TrackId == track.Id);
        play.ExclusionReason.Should().BeNull();
        play.ProcessedAt.Should().BeNull("counts are decided by the sweep, not the request");
        (await db.TrackPlayDailyAggregates.AnyAsync(a => a.TrackId == track.Id)).Should().BeFalse("no counter is touched in the request path");
        play.UaClass.Should().Be(UaClass.Browser);
        play.IpPrefixHash.Should().HaveLength(64);
        play.DeviceHash.Should().HaveLength(64).And.NotBe(play.IpPrefixHash);
    }

    [Fact]
    public async Task AReplayedToken_WithANewEvent_IsRecordedAsTokenReplay_AndTheSameEventIsNotRecordedTwice()
    {
        Track track = await VisibleTrackAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = await StartPlayAsync(client, track.Id);
        Guid eventId = Guid.NewGuid();

        (await CompleteAsync(client, token, eventId)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await CompleteAsync(client, token, eventId)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await PlayCountAsync(track.Id)).Should().Be(1);
        (await CompleteAsync(client, token, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.Accepted);

        await using AppDbContext db = fixture.CreateDbContext();
        List<PlayEvent> plays = await db.PlayEvents.Where(e => e.TrackId == track.Id).ToListAsync();
        plays.Should().HaveCount(2);
        plays.Count(p => p.ExclusionReason == PlayExclusionReason.TokenReplay).Should().Be(1);
    }

    [Fact]
    public async Task ARaceOnTheSameClientEvent_IsAbsorbedByTheUniqueKey_NotA500()
    {
        Track track = await VisibleTrackAsync();
        using IHost host = await StartAsync(store: new InMemoryPlayTokenReplayStore(alwaysFresh: true));
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = await StartPlayAsync(client, track.Id);
        Guid eventId = Guid.NewGuid();

        (await CompleteAsync(client, token, eventId)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await CompleteAsync(client, token, eventId)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        (await PlayCountAsync(track.Id)).Should().Be(1);
    }

    [Fact]
    public async Task AForgedToken_Is422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        HttpResponseMessage response = await CompleteAsync(client, "forged.token", Guid.NewGuid());
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task WithIngestionOff_BothRoutesAre404()
    {
        Track track = await VisibleTrackAsync();
        using IHost host = await StartAsync(new PlayOptions());
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/plays/start", null, new StartPlayRequest(track.Id)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CompleteAsync(client, "x.y", Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PlayCountAsync(track.Id)).Should().Be(0);
    }

    [Fact]
    public async Task CreatorStats_AnotherCreatorGets404_AndAListenerGets403()
    {
        Guid owner = Guid.NewGuid();
        Track track = await VisibleTrackAsync(owner);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/creator/tracks/{track.Id}/stats";

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(owner, "creator"))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(intruder, "creator"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "listener"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/platform/tracks/{track.Id}/play-exclusions", ApiTestHost.Token(owner, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/platform/tracks/{track.Id}/play-exclusions", ApiTestHost.Token(Guid.NewGuid(), "admin")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SweepAggregateAndCharts_RunOnMySql_TheChartIsFilteredOnRead_AndARebuildClosesTheGap()
    {
        Track leader = await VisibleTrackAsync();
        Track runnerUp = await VisibleTrackAsync();
        Guid creatorOfSelfPlay = Guid.NewGuid();
        Track third = await VisibleTrackAsync(creatorOfSelfPlay);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            DateTime at = Now.AddMinutes(-30);
            for (int i = 0; i < 4; i++) db.PlayEvents.Add(Play(leader.Id, Guid.NewGuid(), at.AddSeconds(i)));
            for (int i = 0; i < 3; i++) db.PlayEvents.Add(Play(runnerUp.Id, Guid.NewGuid(), at.AddSeconds(10 + i)));
            db.PlayEvents.Add(Play(third.Id, Guid.NewGuid(), at.AddSeconds(20)));
            db.PlayEvents.Add(Play(third.Id, creatorOfSelfPlay, at.AddSeconds(21)));
            db.PlayEvents.Add(Play(third.Id, null, at.AddSeconds(22)));
            await db.SaveChangesAsync();
        }

        TimeProvider clock = TimeProvider.System;
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            PlayFraudSweeper sweeper = new(db, Options.Create(new PlayOptions { SweepBatchSize = 10_000 }), Options.Create(new ChartOptions()), clock);
            PlaySweepResult swept;
            do { swept = await sweeper.SweepAsync(default); } while (swept.Processed > 0);
            DateOnly today = DateOnly.FromDateTime(Now);
            await new PlayAggregator(db).AggregateAsync(today.AddDays(-1), today, default);
            await new ChartComputer(db, Options.Create(new ChartOptions()), clock).ComputeAsync(ChartComputer.WeekStart(DateOnly.FromDateTime(Now.AddMinutes(-30))), default);
        }

        await using (AppDbContext db = fixture.CreateDbContext())
        {
            List<PlayEvent> thirdPlays = await db.PlayEvents.Where(e => e.TrackId == third.Id).OrderBy(e => e.ReceivedAt).ToListAsync();
            thirdPlays.Select(e => e.ExclusionReason).Should().Equal(null, PlayExclusionReason.SelfPlay, PlayExclusionReason.AnonymousNotCounted);
            TrackPlayDailyAggregate aggregate = await db.TrackPlayDailyAggregates.SingleAsync(a => a.TrackId == third.Id);
            (aggregate.QualifiedPlays, aggregate.ChartEligiblePlays, aggregate.DistinctChartEligibleListeners).Should().Be((2, 1, 1));
        }

        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        HttpResponseMessage response = await client.GetAsync("/api/v1/charts/top-100?limit=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.Public.Should().BeTrue();
        List<Guid> order = (await response.Content.ReadFromJsonAsync<ChartResponse>())!.Entries.Select(e => e.Track.Id).ToList();
        order.IndexOf(leader.Id).Should().BeLessThan(order.IndexOf(runnerUp.Id));
        order.IndexOf(runnerUp.Id).Should().BeLessThan(order.IndexOf(third.Id));

        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track hidden = await db.Tracks.SingleAsync(t => t.Id == runnerUp.Id);
            hidden.Hide("taken down", Now);
            await db.SaveChangesAsync();
        }
        ChartResponse filtered = (await client.GetFromJsonAsync<ChartResponse>("/api/v1/charts/top-100?limit=100"))!;
        filtered.Entries.Select(e => e.Track.Id).Should().NotContain(runnerUp.Id).And.Contain(leader.Id);

        await using (AppDbContext db = fixture.CreateDbContext())
        {
            int written = await new ChartComputer(db, Options.Create(new ChartOptions()), clock).RebuildForTrackAsync(runnerUp.Id, default);
            written.Should().BeGreaterThan(0);
            ChartSnapshot current = await db.ChartSnapshots.SingleAsync(s => s.ChartType == ChartType.OverallTop100 && s.IsCurrent);
            (await db.ChartSnapshotEntries.AnyAsync(e => e.SnapshotId == current.Id && e.TrackId == runnerUp.Id)).Should().BeFalse();
        }
    }

    private static PlayEvent Play(Guid trackId, Guid? user, DateTime at) =>
        new(trackId, user, "dev-" + Guid.NewGuid().ToString("N"), "ip-" + Guid.NewGuid().ToString("N"), 1, UaClass.Browser, PlaySource.Web,
            60_000, 180_000, at.AddMinutes(-2), at, Guid.NewGuid(), null);

    [Fact]
    public async Task RetentionPurge_RunsOnMySql_DeletingOnlyOldProcessedRows()
    {
        Track track = await VisibleTrackAsync();
        PlayEvent old = Play(track.Id, Guid.NewGuid(), Now.AddDays(-400));
        old.Process(null, Now.AddDays(-400));
        PlayEvent recent = Play(track.Id, Guid.NewGuid(), Now.AddDays(-2));
        recent.Process(null, Now.AddDays(-2));
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.PlayEvents.AddRange(old, recent);
            await db.SaveChangesAsync();
        }

        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await new PlayRetentionPurger(db, Options.Create(new RetentionOptions()), TimeProvider.System).PurgeAsync(default)).Should().BeNull();
            (await new PlayRetentionPurger(db, Options.Create(new RetentionOptions { PlayEventDays = 365 }), TimeProvider.System).PurgeAsync(default))
                .Should().BeGreaterThanOrEqualTo(1);
        }

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.PlayEvents.Where(e => e.TrackId == track.Id).Select(e => e.Id).ToListAsync()).Should().Equal(recent.Id);
    }

    [Fact]
    public async Task StaffPicks_AreAdminOnly_AndShowOnThePublicChart()
    {
        Track track = await VisibleTrackAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/staff-picks", ApiTestHost.Token(Guid.NewGuid(), "creator"), new AddStaffPickRequest(track.Slug)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        HttpResponseMessage added = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/staff-picks", admin, new AddStaffPickRequest(track.Slug));
        added.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/staff-picks", admin, new AddStaffPickRequest(track.Slug)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>("/api/v1/charts/staff-picks?limit=100"))!;
        chart.Entries.Select(e => e.Track.Id).Should().Contain(track.Id);

        StaffPickResponse pick = (await added.Content.ReadFromJsonAsync<StaffPickResponse>())!;
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/platform/staff-picks/{pick.Id}", admin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task UnknownChartTypes_Are404_AndAGenreChartNeedsAKnownGenre()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        (await client.GetAsync("/api/v1/charts/nonsense")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/charts/genre-top-100?genre=no-such-genre")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/charts/genre-top-100")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task PlayRoutes_CarryThePlaysRateLimitPolicy()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        string? PolicyOf(string pattern, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        PolicyOf("/api/v1/plays/start", "POST").Should().Be("plays");
        PolicyOf("/api/v1/plays/complete", "POST").Should().Be("plays");
        PolicyOf("/api/v1/charts/{type}", "GET").Should().Be("public-read");
    }
}
