using System.Collections.Concurrent;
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
using Microsoft.Extensions.Logging;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Moderation;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Plays;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

internal sealed class RecordingCatalogCache : ICatalogCache
{
    public ConcurrentBag<string> Removed { get; } = [];
    public Task<string?> GetAsync(string key, CancellationToken ct) => Task.FromResult<string?>(null);
    public Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken ct) => Task.CompletedTask;

    public Task RemoveAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        foreach (string k in keys) Removed.Add(k);
        return Task.CompletedTask;
    }
}

internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Messages { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Logger(this);
    public void Dispose() { }

    private sealed class Logger(CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.Messages.Enqueue(formatter(state, exception));
    }
}

/// <summary>
/// Risk-areas P5 against a real database: anonymous reports (one row, honeypot, rate-limit policy), the admin
/// authorization matrix, decisions and their propagation (410 for taken down, 404 for every other hiding level, charts
/// filtered, caches invalidated), creators' own notices and appeals, frozen statements, notification rows with no
/// personal data in logs, and the full report → takedown → appeal → restore flow.
/// </summary>
[Collection("Database")]
public class ModerationEndpointTests(DatabaseFixture fixture)
{
    private const string ReporterEmail = "rights.holder@test.local";
    private readonly RecordingCatalogCache _cache = new();
    private readonly CapturingLoggerProvider _logs = new();
    private readonly INotificationService _email = Substitute.For<INotificationService>();

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapModerationEndpoints();
            e.MapCatalogEndpoints();
            e.MapPlayEndpoints();
        }, services =>
        {
            services.AddSingleton<ILoggerProvider>(_logs);
            services.AddSingleton<ICatalogCache>(_cache);
            services.AddSingleton(_email);
            IPlayClientContext client = Substitute.For<IPlayClientContext>();
            client.Describe().Returns(new PlayClient(new string('a', 64), new string('b', 64), UaClass.Browser, 1));
            services.AddSingleton(client);
            services.AddOptions<ModerationOptions>();
            services.AddScoped<ModerationPropagation>();
            services.AddScoped<ModerationNotifier>();
            services.AddScoped<ModerationSignals>();
        });

    private async Task<(Artist Artist, Track Track)> PublishedAsync(Guid? ownerUserId = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, ownerUserId ?? Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return (artist, track);
    }

    private static string Admin() => ApiTestHost.Token(Guid.NewGuid(), "admin");

    private static FileContentReportRequest Report(Guid trackId, string reason = "Spam") =>
        reason == "RightsClaim"
            ? new FileContentReportRequest("Track", trackId, reason, "This is my recording.", "Rights Holder", ReporterEmail, true, "https://example.org/original")
            : new FileContentReportRequest("Track", trackId, reason, "Looks like spam.");

    private async Task<ContentReport> SingleReportAsync(Guid trackId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.ContentReports.SingleAsync(r => r.TargetId == trackId);
    }

    [Fact]
    public async Task AnAnonymousReport_WritesOneRow_AndNothingElse_AndAHoneypotStoresNothing()
    {
        (_, Track track) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage bot = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/reports", null,
            Report(track.Id) with { Website = "https://spam.example" });
        bot.StatusCode.Should().Be(HttpStatusCode.Accepted);
        await using (AppDbContext db = fixture.CreateDbContext())
            (await db.ContentReports.AnyAsync(r => r.TargetId == track.Id)).Should().BeFalse();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/reports", null, Report(track.Id))).StatusCode.Should().Be(HttpStatusCode.Accepted);

        ContentReport report = await SingleReportAsync(track.Id);
        report.ReporterUserId.Should().BeNull();
        report.SourceIpHash.Should().HaveLength(64);
        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Tracks.SingleAsync(t => t.Id == track.Id)).Status.Should().Be(TrackStatus.Published);
        (await check.ModerationDecisions.AnyAsync(d => d.TargetId == track.Id)).Should().BeFalse();
        _email.ReceivedCalls().Should().BeEmpty();
        _cache.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task ReportsForHiddenTargets_Are404_AndRightsClaimsNeedContactDetails()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track draft) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        (_, Track track) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/reports", null, Report(draft.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/reports", null,
            new FileContentReportRequest("Track", track.Id, "RightsClaim", "Mine."))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    public static IEnumerable<object[]> AdminRoutes()
    {
        Guid id = Guid.NewGuid();
        yield return ["GET", "/api/v1/platform/moderation/reports"];
        yield return ["GET", $"/api/v1/platform/moderation/reports/{id}"];
        yield return ["POST", $"/api/v1/platform/moderation/reports/{id}/assign"];
        yield return ["POST", $"/api/v1/platform/moderation/reports/{id}/notes"];
        yield return ["POST", $"/api/v1/platform/moderation/reports/{id}/decisions"];
        yield return ["POST", "/api/v1/platform/moderation/decisions"];
        yield return ["GET", "/api/v1/platform/moderation/flags"];
        yield return ["POST", $"/api/v1/platform/moderation/flags/{id}/resolve"];
        yield return ["GET", "/api/v1/platform/moderation/appeals"];
        yield return ["POST", $"/api/v1/platform/moderation/appeals/{id}/decide"];
        yield return ["GET", "/api/v1/platform/moderation/protected-names"];
        yield return ["POST", "/api/v1/platform/moderation/protected-names"];
        yield return ["DELETE", $"/api/v1/platform/moderation/protected-names/{id}"];
        yield return ["GET", $"/api/v1/platform/creators/{id}/moderation"];
        yield return ["POST", $"/api/v1/platform/creators/{id}/suspend"];
        yield return ["POST", $"/api/v1/platform/creators/{id}/unsuspend"];
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoutes_Are401Anonymous_403ForListenersAndCreators_AndOpenToAdmins(string method, string path)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        HttpMethod m = new(method);
        object? body = method == "POST" ? new { } : null;

        (await ApiTestHost.SendAsync(client, m, path, null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, m, path, ApiTestHost.Token(Guid.NewGuid(), "listener"), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, m, path, ApiTestHost.Token(Guid.NewGuid(), "creator"), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        HttpStatusCode asAdmin = (await ApiTestHost.SendAsync(client, m, path, Admin(), body)).StatusCode;
        asAdmin.Should().NotBe(HttpStatusCode.Unauthorized).And.NotBe(HttpStatusCode.Forbidden);
        if (method == "GET" && !path.Contains("/reports/") && !path.Contains("/creators/")) asAdmin.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheFullFlow_ReportTakedown410Notice_AppealUpheld_RestoresTheExactPriorStatus()
    {
        Guid ownerUser = Guid.NewGuid();
        (Artist artist, Track track) = await PublishedAsync(ownerUser);
        await SeedChartAsync(track.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = Admin();
        string owner = ApiTestHost.Token(ownerUser, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/reports", null, Report(track.Id, "RightsClaim"))).StatusCode.Should().Be(HttpStatusCode.Accepted);
        ContentReportPageResponse queue = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/moderation/reports?status=Open&pageSize=100", admin))
            .Content.ReadFromJsonAsync<ContentReportPageResponse>())!;
        ContentReportSummaryResponse item = queue.Items.Single(i => i.TargetId == track.Id);
        item.Priority.Should().Be("High");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/moderation/reports/{item.Id}/assign", admin, new AssignReportRequest()))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/moderation/reports/{item.Id}/notes", admin, new AddModerationNoteRequest("Checked the claimed URL.")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage decided = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/moderation/reports/{item.Id}/decisions", admin,
            new ModerationDecisionRequest("TakeDown", "RightsInfringement", "The reporter showed an earlier release of the same recording.", true));
        decided.StatusCode.Should().Be(HttpStatusCode.Created);
        ModerationDecisionResponse decision = (await decided.Content.ReadFromJsonAsync<ModerationDecisionResponse>())!;

        // Gone from every public surface that exists: 410 on the page, filtered from the chart; caches invalidated.
        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone);
        ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>("/api/v1/charts/top-100?limit=100"))!;
        chart.Entries.Select(e => e.Track.Id).Should().NotContain(track.Id);
        _cache.Removed.Should().Contain([CatalogCacheKeys.Track(track.Slug), CatalogCacheKeys.SeoTrack(track.Slug), CatalogCacheKeys.Embed(track.Slug)]);

        // The creator is told; the reporter is told; nothing personal is logged.
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.NotificationLogs.CountAsync(n => n.RecipientType == NotificationRecipientType.Artist && n.RecipientId == artist.Id)).Should().BeGreaterThan(0);
            (await db.NotificationLogs.CountAsync(n => n.RecipientType == NotificationRecipientType.Reporter && n.RecipientId == item.Id)).Should().Be(2);
            (await db.ContentReports.SingleAsync(r => r.Id == item.Id)).Status.Should().Be(ContentReportStatus.Actioned);
        }
        await _email.Received().SendEmailAsync(ReporterEmail, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        _logs.Messages.Should().NotContain(m => m.Contains(ReporterEmail) || m.Contains(artist.Email) || m.Contains("Rights Holder"));

        // The creator sees the frozen statement and appeals; a later edit does not change the statement.
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == track.Id);
            t.Edit("Edited after the decision", null, null, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        List<ModerationNoticeResponse> notices = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/moderation", owner))
            .Content.ReadFromJsonAsync<List<ModerationNoticeResponse>>())!;
        ModerationNoticeResponse notice = notices.Single(n => n.DecisionId == decision.Id);
        notice.Statement.TargetTitle.Should().Be(track.Title);
        notice.Statement.FactsAndCircumstances.Should().Contain("earlier release");
        notice.CanAppeal.Should().BeTrue();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/moderation/{decision.Id}/appeal", owner, new SubmitAppealRequest("I made it in 2025; here is the session.")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/moderation/{decision.Id}/appeal", owner, new SubmitAppealRequest("Again.")))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        List<ModerationAppealResponse> appeals = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/moderation/appeals?status=Pending", admin))
            .Content.ReadFromJsonAsync<List<ModerationAppealResponse>>())!;
        ModerationAppealResponse appeal = appeals.Single(a => a.DecisionId == decision.Id);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/moderation/appeals/{appeal.Id}/decide", admin, new DecideAppealRequest(true, "Session files check out.")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await using (AppDbContext db = fixture.CreateDbContext())
            (await db.Tracks.SingleAsync(t => t.Id == track.Id)).Status.Should().Be(TrackStatus.Published);
        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task EveryHidingLevel_IsOffThePublicPageAndTheChart_410OnlyForTakedowns()
    {
        (_, Track hiddenTrack) = await PublishedAsync();
        (_, Track inTakenDownRelease) = await PublishedAsync();
        (Artist suspended, Track bySuspended) = await PublishedAsync();
        await SeedChartAsync(hiddenTrack.Id, inTakenDownRelease.Id, bySuspended.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = Admin();

        async Task DecideAsync(string targetType, Guid id, string action) =>
            (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/moderation/decisions", admin,
                new ModerationDecisionRequest(action, "Spam", "Facts.", false, null, targetType, id))).StatusCode.Should().Be(HttpStatusCode.Created);

        await DecideAsync("Track", hiddenTrack.Id, "Hide");
        await DecideAsync("Release", inTakenDownRelease.ReleaseId, "TakeDown");
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/creators/{suspended.Id}/suspend", admin, new SuspendCreatorRequest("Spam", "Facts.")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await client.GetAsync($"/api/v1/tracks/{hiddenTrack.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/v1/tracks/{inTakenDownRelease.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone);
        (await client.GetAsync($"/api/v1/tracks/{bySuspended.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>("/api/v1/charts/top-100?limit=100"))!;
        chart.Entries.Select(e => e.Track.Id).Should().NotContain([hiddenTrack.Id, inTakenDownRelease.Id, bySuspended.Id]);

        CreatorModerationStatusResponse status = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/platform/creators/{suspended.Id}/moderation", admin))
            .Content.ReadFromJsonAsync<CreatorModerationStatusResponse>())!;
        status.IsSuspended.Should().BeTrue();
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/creators/{suspended.Id}/unsuspend", admin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/v1/tracks/{bySuspended.Slug}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ACreator_SeesOnlyTheirOwnNotices_AndCannotAppealAnothersDecision()
    {
        Guid mineUser = Guid.NewGuid();
        (_, Track mine) = await PublishedAsync(mineUser);
        (_, Track theirs) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = Admin();
        ModerationDecisionResponse onTheirs = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/moderation/decisions", admin,
            new ModerationDecisionRequest("Warn", "Spam", "Facts.", false, null, "Track", theirs.Id))).Content.ReadFromJsonAsync<ModerationDecisionResponse>())!;
        await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/moderation/decisions", admin,
            new ModerationDecisionRequest("Warn", "Spam", "Facts.", false, null, "Track", mine.Id));
        string token = ApiTestHost.Token(mineUser, "creator");

        List<ModerationNoticeResponse> notices = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/moderation", token))
            .Content.ReadFromJsonAsync<List<ModerationNoticeResponse>>())!;
        notices.Should().ContainSingle().Which.Statement.TargetId.Should().Be(mine.Id);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/moderation/{onTheirs.Id}/appeal", token, new SubmitAppealRequest("Not mine.")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/moderation", ApiTestHost.Token(Guid.NewGuid(), "listener")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheReportRoute_CarriesTheReportCreatePolicy()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == "/api/v1/reports")
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("report-create");
    }

    /// <summary>A fresh current Top 100 snapshot ranking these tracks in order.</summary>
    private async Task SeedChartAsync(params Guid[] trackIds)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        foreach (ChartSnapshot current in await db.ChartSnapshots.Where(s => s.ChartType == ChartType.OverallTop100 && s.IsCurrent).ToListAsync())
            current.Supersede();
        DateOnly week = DateOnly.FromDateTime(DateTime.UtcNow);
        int version = 1 + (await db.ChartSnapshots.Select(s => (int?)s.Version).MaxAsync() ?? 0);
        ChartSnapshot snapshot = new(ChartType.OverallTop100, null, ChartPeriodType.Weekly, week, week.AddDays(6), version, DateTime.UtcNow);
        for (int i = 0; i < trackIds.Length; i++)
            snapshot.Entries.Add(new ChartSnapshotEntry(snapshot.Id, i + 1, trackIds[i], 10 - i, 10 - i, null));
        db.ChartSnapshots.Add(snapshot);
        await db.SaveChangesAsync();
    }
}
