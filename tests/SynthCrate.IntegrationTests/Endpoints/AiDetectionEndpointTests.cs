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
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services.AiDetection;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// AI detection P3/P4 against a real database: the public field on <c>GET /api/v1/tracks/{slug}</c> in each state,
/// no leak through a hidden or draft track, the creator routes' ownership 404 and role 403, the admin routes' 403
/// for everyone else, and the audited admin rescan and score-visibility writes.
/// </summary>
[Collection("Database")]
public class AiDetectionEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCatalogEndpoints();
            e.MapCreatorCatalogEndpoints();
            e.MapAiDetectionEndpoints();
        }, services =>
        {
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
            services.AddOptions<AiDetectionOptions>();
            services.AddScoped<IAiScanRequester, AiScanRequester>();
            IAiDetectionQuota quota = Substitute.For<IAiDetectionQuota>();
            quota.GetSnapshotAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
                .Returns(new AiDetectionQuotaSnapshot(0, 3, 40, null, 497, 9960));
            services.AddSingleton(quota);
            IAiDetectionReadiness readiness = Substitute.For<IAiDetectionReadiness>();
            readiness.IsConfigured.Returns(true);
            services.AddSingleton(readiness);
            services.AddSingleton<IAiMusicDetector>(new FakeAiMusicDetector());
        });

    private async Task<(Artist Artist, Track Track)> PublishedAsync(Guid? owner = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, owner ?? Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return (artist, track);
    }

    private async Task<TrackAiScan> CompletedScanAsync(Guid trackId, decimal confidence, DateTime? at = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        DateTime when = at ?? Now;
        TrackAiScan scan = new(trackId, AiScanTrigger.Upload, "ShLabs", when);
        scan.Start(when);
        scan.Complete(new AiDetectionResult("v4.3", "full", 200, null, 97, confidence, AiScanPrediction.PureAi, "Suno", 90, null,
            Enumerable.Range(0, 4).Select(i => new AiDetectionWindow(i * 10, i < 3 ? 90 : 10, 50)).ToList(), "{\"result\":{}}"), 50, when);
        db.TrackAiScans.Add(scan);
        await db.SaveChangesAsync();
        return scan;
    }

    private async Task MutateTrackAsync(Guid trackId, Action<Track> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        change(await db.Tracks.SingleAsync(t => t.Id == trackId));
        await db.SaveChangesAsync();
    }

    private static async Task<PublicTrackResponse> PublicAsync(HttpClient client, string slug) =>
        (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{slug}"))!;

    [Fact]
    public async Task ThePublicTrack_CarriesTheDetection_ScoredInconclusiveUnscannedAndHidden()
    {
        (_, Track scored) = await PublishedAsync();
        (_, Track inconclusive) = await PublishedAsync();
        (_, Track unscanned) = await PublishedAsync();
        (_, Track hidden) = await PublishedAsync();
        await CompletedScanAsync(scored.Id, 92, Now.AddDays(-2));
        // A newer pending rescan never blanks the current result.
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.TrackAiScans.Add(new TrackAiScan(scored.Id, AiScanTrigger.Rescan, "ShLabs", Now));
            await db.SaveChangesAsync();
        }
        await CompletedScanAsync(inconclusive.Id, 40);
        await CompletedScanAsync(hidden.Id, 95);
        await MutateTrackAsync(hidden.Id, t => t.HideAiScore("Disputed by the creator", DateTime.UtcNow));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicAiDetectionResponse s = (await PublicAsync(client, scored.Slug)).AiDetection;
        s.State.Should().Be("Scored");
        s.AiInvolvementPercent.Should().Be(75);
        s.Verdict.Should().Be("Fully AI-generated");
        s.LikelyGenerator.Should().Be("Suno");
        s.VocalsAiPercent.Should().Be(90);

        (await PublicAsync(client, inconclusive.Slug)).AiDetection.State.Should().Be("Inconclusive");
        (await PublicAsync(client, unscanned.Slug)).AiDetection.State.Should().Be("NotScanned");

        HttpResponseMessage raw = await client.GetAsync($"/api/v1/tracks/{hidden.Slug}");
        string json = await raw.Content.ReadAsStringAsync();
        PublicAiDetectionResponse h = (await raw.Content.ReadFromJsonAsync<PublicTrackResponse>())!.AiDetection;
        h.State.Should().Be("Hidden");
        h.AiInvolvementPercent.Should().BeNull();
        h.Verdict.Should().BeNull();
        h.VocalsAiPercent.Should().BeNull();
        json.Should().NotContain("Disputed by the creator", "the admin's reason is never public");
    }

    [Fact]
    public async Task AHiddenOrDraftTrack_IsStill404_NoLeakThroughTheNewField()
    {
        (_, Track hiddenTrack) = await PublishedAsync();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track draft) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        await CompletedScanAsync(hiddenTrack.Id, 95);
        await CompletedScanAsync(draft.Id, 95);
        await MutateTrackAsync(hiddenTrack.Id, t => t.Hide("x", DateTime.UtcNow));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks/{hiddenTrack.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/v1/tracks/{draft.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TheCreatorView_IsTheOwners_AnotherCreatorGets404_AndAListener403()
    {
        Guid ownerId = Guid.NewGuid();
        (_, Track track) = await PublishedAsync(ownerId);
        await CompletedScanAsync(track.Id, 95);
        await MutateTrackAsync(track.Id, t => t.HideAiScore("Under review", DateTime.UtcNow));
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/creator/tracks/{track.Id}/ai-detection";

        HttpResponseMessage own = await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(ownerId, "creator"));
        own.StatusCode.Should().Be(HttpStatusCode.OK);
        CreatorAiDetectionResponse body = (await own.Content.ReadFromJsonAsync<CreatorAiDetectionResponse>())!;
        body.Public.State.Should().Be("Scored", "the creator still sees a hidden score");
        body.HiddenByAdmin.Should().BeTrue();
        body.ProbabilityAi.Should().Be(97);
        body.Confidence.Should().Be(95);
        body.DeclaredVocals.Should().Be("SyntheticVocals");
        body.DeclaredGenerator.Should().NotBeNullOrEmpty();
        body.HasCompletedScan.Should().BeTrue();
        body.NextRescanDue.Should().BeCloseTo(Now.AddDays(30), TimeSpan.FromMinutes(5));

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(intruder, "creator"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "listener"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "admin"))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AReviewRequest_IsTheOwners_RaisesAFlagTheAdminSees_AndQueuesARescan_ThenRefusesASecond()
    {
        Guid ownerId = Guid.NewGuid();
        (Artist artist, Track track) = await PublishedAsync(ownerId);
        (_, Track unscanned) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        TrackAiScan scan = await CompletedScanAsync(track.Id, 95);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/creator/tracks/{track.Id}/ai-detection/review-request";
        string owner = ApiTestHost.Token(ownerId, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, url, ApiTestHost.Token(intruder, "creator"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, url, ApiTestHost.Token(Guid.NewGuid(), "listener"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{unscanned.Id}/ai-detection/review-request", owner))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, url, owner)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        HttpResponseMessage second = await ApiTestHost.SendAsync(client, HttpMethod.Post, url, owner);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.Content.ReadAsStringAsync()).Should().Contain("A review is already open for this track.");

        // The flag is in the admin's flags list, with no creator text; a rescan is queued; the action is audited.
        using IServiceScope scope = host.Services.CreateScope();
        List<ModerationFlagResponse> flags = await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new SynthCrate.Application.Moderation.GetModerationFlagsQuery("Open"));
        ModerationFlagResponse flag = flags.Should().ContainSingle(f => f.TargetId == track.Id).Subject;
        flag.Type.Should().Be("AiScanReviewRequested");
        flag.Detail.Should().Be($"Creator asked for a review of AI scan {scan.Id}.");

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.TrackAiScans.SingleAsync(s => s.TrackId == track.Id && s.Status == AiScanStatus.Pending))
            .Trigger.Should().Be(AiScanTrigger.CreatorReviewRequest);
        (await db.AuditLogEntries.SingleAsync(a => a.TargetId == track.Id)).Action.Should().Be("AiDetection.ReviewRequested");

        // The creator's view now says a review is open.
        CreatorAiDetectionResponse view = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get,
            $"/api/v1/creator/tracks/{track.Id}/ai-detection", owner)).Content.ReadFromJsonAsync<CreatorAiDetectionResponse>())!;
        view.ReviewRequestOpen.Should().BeTrue();
        view.LatestStatus.Should().Be("Pending");
        view.Public.State.Should().Be("Scored", "the public page keeps the current score until the new scan completes");
    }

    [Fact]
    public async Task ASuspendedCreatorsReviewRequest_Is403()
    {
        Guid ownerId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, ownerId, suspended: true);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await CompletedScanAsync(track.Id, 95);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{track.Id}/ai-detection/review-request",
            ApiTestHost.Token(ownerId, "creator"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task EveryPlatformRoute_Is403ForACreatorAndAListener()
    {
        (_, Track track) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        (HttpMethod Method, string Url, object? Body)[] routes =
        [
            (HttpMethod.Get, "/api/v1/platform/ai-detection/status", null),
            (HttpMethod.Get, "/api/v1/platform/ai-detection/scans", null),
            (HttpMethod.Get, $"/api/v1/platform/ai-detection/scans/{Guid.NewGuid()}", null),
            (HttpMethod.Post, $"/api/v1/platform/tracks/{track.Id}/ai-detection/rescan", null),
            (HttpMethod.Put, $"/api/v1/platform/tracks/{track.Id}/ai-detection/visibility", new SetAiScoreVisibilityRequest(true, "x")),
        ];
        foreach (string role in new[] { "creator", "listener" })
            foreach ((HttpMethod method, string url, object? body) in routes)
                (await ApiTestHost.SendAsync(client, method, url, ApiTestHost.Token(Guid.NewGuid(), role), body)).StatusCode
                    .Should().Be(HttpStatusCode.Forbidden, $"{role} {method} {url}");
        (await client.GetAsync("/api/v1/platform/ai-detection/status")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnAdminRescan_CreatesAnAdminRequestScan_AndAnAuditRow()
    {
        (_, Track track) = await PublishedAsync();
        Guid admin = Guid.NewGuid();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/tracks/{track.Id}/ai-detection/rescan", ApiTestHost.Token(admin, "admin"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<AdminAiScanResponse>())!.Trigger.Should().Be("AdminRequest");

        await using AppDbContext db = fixture.CreateDbContext();
        TrackAiScan scan = await db.TrackAiScans.SingleAsync(s => s.TrackId == track.Id);
        scan.Trigger.Should().Be(AiScanTrigger.AdminRequest);
        scan.Status.Should().Be(AiScanStatus.Pending);
        AuditLogEntry audit = await db.AuditLogEntries.SingleAsync(a => a.TargetId == track.Id);
        audit.Action.Should().Be("AiDetection.RescanRequested");
        audit.ActorUserId.Should().Be(admin);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/tracks/{Guid.NewGuid()}/ai-detection/rescan", ApiTestHost.Token(admin, "admin")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task HidingAndShowingTheScore_WritesAuditRows_AndHidingNeedsAReason()
    {
        (_, Track track) = await PublishedAsync();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/platform/tracks/{track.Id}/ai-detection/visibility";

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, url, admin, new SetAiScoreVisibilityRequest(true, null))).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, url, admin, new SetAiScoreVisibilityRequest(true, new string('x', 301)))).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, url, admin, new SetAiScoreVisibilityRequest(true, "Creator disputes the scan"))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        await using (AppDbContext db = fixture.CreateDbContext())
            (await db.Tracks.SingleAsync(t => t.Id == track.Id)).AiScoreHiddenReason.Should().Be("Creator disputes the scan");

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, url, admin, new SetAiScoreVisibilityRequest(false, null))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Tracks.SingleAsync(t => t.Id == track.Id)).AiScoreHiddenReason.Should().BeNull();
        (await check.AuditLogEntries.Where(a => a.TargetId == track.Id).OrderBy(a => a.CreatedAt).Select(a => a.Action).ToListAsync())
            .Should().Equal("AiDetection.ScoreHidden", "AiDetection.ScoreShown");
    }

    [Fact]
    public async Task TheAdminStatusAndScanList_Answer()
    {
        (_, Track track) = await PublishedAsync();
        TrackAiScan scan = await CompletedScanAsync(track.Id, 90);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            // In scope (O6) means published or processed **with an original**.
            Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
            db.Entry(row).Property(t => t.OriginalObjectKey).CurrentValue = $"audio/original/{track.Id:N}/x.flac";
            await db.SaveChangesAsync();
        }
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage status = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/ai-detection/status", admin);
        status.StatusCode.Should().Be(HttpStatusCode.OK);
        AiDetectionStatusResponse s = (await status.Content.ReadFromJsonAsync<AiDetectionStatusResponse>())!;
        s.Enabled.Should().BeTrue();
        s.Configured.Should().BeTrue();
        s.VendorTermsReviewed.Should().BeFalse();
        s.LimitPerDay.Should().Be(500);
        s.UsedToday.Should().Be(3);
        s.VendorRemainingDaily.Should().Be(497);
        s.TracksInScope.Should().BeGreaterThan(0);

        AdminAiScanPageResponse page = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get,
            $"/api/v1/platform/ai-detection/scans?trackId={track.Id}", admin)).Content.ReadFromJsonAsync<AdminAiScanPageResponse>())!;
        page.Items.Should().ContainSingle().Which.TrackTitle.Should().Be("Seed Track");
        page.Items[0].CreatorName.Should().Be("Seed Creator");

        AdminAiScanDetailResponse detail = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get,
            $"/api/v1/platform/ai-detection/scans/{scan.Id}", admin)).Content.ReadFromJsonAsync<AdminAiScanDetailResponse>())!;
        detail.VendorResponseJson.Should().Contain("result");
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/ai-detection/scans?status=Nonsense", admin)).StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);
    }
}
