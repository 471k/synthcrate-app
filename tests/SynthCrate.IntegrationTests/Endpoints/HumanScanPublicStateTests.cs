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
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// PD67 (D39 P3) against a real database: a track whose detector said "human-made" shows "UnderReview" while an
/// <c>AiScanScoresHuman</c> flag is open and "Reviewed" once it is resolved (no numbers, no verdict); a human-made scan
/// with no flag keeps its score without the verdict; "Human-made" is in no public payload; the SEO payload doesn't
/// change with the flag; the creator still sees the full figures, and (PD70) is told what listeners see.
/// </summary>
[Collection("Database")]
public class HumanScanPublicStateTests(DatabaseFixture fixture)
{
    private const string Site = "https://synthcrate.test";
    private static readonly DateTime Now = DateTime.UtcNow;

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCatalogEndpoints();
            e.MapSeoEndpoints();
            e.MapCreatorCatalogEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns(Site);
            services.AddSingleton(settings);
            // Never caches, so the SEO payload is built afresh on every read.
            services.AddScoped<ICatalogCache, RecordingCatalogCache>();
            services.AddScoped<CatalogChangeEffects>();
            services.AddOptions<SeoOptions>();
            services.AddOptions<ReleaseCoverOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddOptions<AiDetectionOptions>();
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });

    private async Task<Track> PublishedAsync(Guid? owner = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, owner ?? Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return track;
    }

    private async Task ScanAsync(Guid trackId, AiScanPrediction prediction, decimal confidence, DateTime at)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        TrackAiScan scan = new(trackId, AiScanTrigger.Upload, "ShLabs", at);
        scan.Start(at);
        scan.Complete(new AiDetectionResult("v4.3", "full", 200, null, 12, confidence, prediction, "Suno", 10, null,
            Enumerable.Range(0, 4).Select(i => new AiDetectionWindow(i * 10, i < 1 ? 90 : 10, 50)).ToList(), "{\"result\":{}}"), 50, at);
        db.TrackAiScans.Add(scan);
        await db.SaveChangesAsync();
    }

    private async Task<Guid> FlagAsync(Guid trackId, bool resolved = false)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        ModerationFlag flag = new(ModerationFlagType.AiScanScoresHuman, ModerationTargetType.Track, trackId, "Detector scored this track as human-made.", Now);
        if (resolved) flag.Resolve();
        db.ModerationFlags.Add(flag);
        await db.SaveChangesAsync();
        return flag.Id;
    }

    private async Task ResolveAsync(Guid flagId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.ModerationFlags.SingleAsync(f => f.Id == flagId)).Resolve();
        await db.SaveChangesAsync();
    }

    private static async Task<(PublicAiDetectionResponse Detection, string Json)> PublicAsync(HttpClient client, string slug)
    {
        HttpResponseMessage response = await client.GetAsync($"/api/v1/tracks/{slug}");
        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync();
        return ((await response.Content.ReadFromJsonAsync<PublicTrackResponse>())!.AiDetection, json);
    }

    private static readonly PublicAiDetectionResponse Blank = new("x", null, null, null, null, null, false, null, null, null);

    [Fact]
    public async Task EachState_FromSeededScansAndFlags_AndHumanMadeIsInNoPublicPayload()
    {
        Track underReview = await PublishedAsync();
        Track reviewed = await PublishedAsync();
        Track noFlag = await PublishedAsync();
        Track laterAi = await PublishedAsync();
        Track openFlagAiRescan = await PublishedAsync();
        Track hidden = await PublishedAsync();

        await ScanAsync(underReview.Id, AiScanPrediction.HumanMade, 92, Now);
        await FlagAsync(underReview.Id);
        await ScanAsync(reviewed.Id, AiScanPrediction.HumanMade, 92, Now);
        await FlagAsync(reviewed.Id, resolved: true);
        // Confident enough to show, not enough to raise a flag (60 ≤ 70 < 80).
        await ScanAsync(noFlag.Id, AiScanPrediction.HumanMade, 70, Now);
        // Reviewed earlier, then a newer scan scored AI: the score shows as today.
        await ScanAsync(laterAi.Id, AiScanPrediction.HumanMade, 92, Now.AddDays(-3));
        await FlagAsync(laterAi.Id, resolved: true);
        await ScanAsync(laterAi.Id, AiScanPrediction.PureAi, 92, Now);
        // The flag is still open: under review, whatever the newer scan says.
        await ScanAsync(openFlagAiRescan.Id, AiScanPrediction.HumanMade, 92, Now.AddDays(-1));
        await FlagAsync(openFlagAiRescan.Id);
        await ScanAsync(openFlagAiRescan.Id, AiScanPrediction.PureAi, 92, Now);
        // An admin's hide comes first.
        await ScanAsync(hidden.Id, AiScanPrediction.HumanMade, 92, Now);
        await FlagAsync(hidden.Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).HideAiScore("Checking a re-upload", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        List<string> payloads = [];

        (PublicAiDetectionResponse d, string json) = await PublicAsync(client, underReview.Slug);
        payloads.Add(json);
        d.Should().Be(Blank with { State = "UnderReview" });

        (d, json) = await PublicAsync(client, reviewed.Slug);
        payloads.Add(json);
        d.Should().Be(Blank with { State = "Reviewed" });

        (d, json) = await PublicAsync(client, noFlag.Slug);
        payloads.Add(json);
        d.State.Should().Be("Scored");
        d.AiInvolvementPercent.Should().Be(25);
        d.LikelyGenerator.Should().Be("Suno");
        d.Verdict.Should().BeNull("human-made is never a public label (PD38, PD67)");

        (d, json) = await PublicAsync(client, laterAi.Slug);
        payloads.Add(json);
        d.State.Should().Be("Scored");
        d.Verdict.Should().Be("Fully AI-generated");

        (d, json) = await PublicAsync(client, openFlagAiRescan.Slug);
        payloads.Add(json);
        d.Should().Be(Blank with { State = "UnderReview" });

        (d, json) = await PublicAsync(client, hidden.Slug);
        payloads.Add(json);
        d.Should().Be(Blank with { State = "Hidden" });

        payloads.Should().AllSatisfy(p => p.Should().NotContain("Human-made").And.NotContain("HumanMade"));
    }

    [Fact]
    public async Task TheSeoPayload_IsTheSame_BeforeDuringAndAfterTheReview()
    {
        Track track = await PublishedAsync();
        await ScanAsync(track.Id, AiScanPrediction.HumanMade, 92, Now);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/public/seo/track/{track.Slug}";

        string before = await client.GetStringAsync(url);
        Guid flagId = await FlagAsync(track.Id);
        string during = await client.GetStringAsync(url);
        await ResolveAsync(flagId);
        string after = await client.GetStringAsync(url);

        during.Should().Be(before);
        after.Should().Be(before);
        before.Should().NotContain("Human-made").And.NotContain("under review").And.NotContain("Reviewed");
        (await PublicAsync(client, track.Slug)).Detection.State.Should().Be("Reviewed");
    }

    [Fact]
    public async Task TheCreator_StillSeesTheFullFigures_WhileListenersSeeUnderReview()
    {
        Guid ownerId = Guid.NewGuid();
        Track track = await PublishedAsync(ownerId);
        await ScanAsync(track.Id, AiScanPrediction.HumanMade, 92, Now);
        await FlagAsync(track.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage own = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}/ai-detection",
            ApiTestHost.Token(ownerId, "creator"));
        CreatorAiDetectionResponse body = (await own.Content.ReadFromJsonAsync<CreatorAiDetectionResponse>())!;
        body.Public.State.Should().Be("Scored");
        body.Public.AiInvolvementPercent.Should().Be(25);
        body.Public.Verdict.Should().Be("Human-made");
        body.Confidence.Should().Be(92);

        (await PublicAsync(client, track.Slug)).Detection.State.Should().Be("UnderReview");
    }

    private static async Task<CreatorAiDetectionResponse> CreatorAsync(HttpClient client, Guid trackId, string token)
    {
        HttpResponseMessage own = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{trackId}/ai-detection", token);
        own.EnsureSuccessStatusCode();
        return (await own.Content.ReadFromJsonAsync<CreatorAiDetectionResponse>())!;
    }

    [Fact]
    public async Task TheCreatorsListenerState_IsWhatListenersGet_DuringAndAfterAReview_AndWhenHidden()
    {
        Guid ownerId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, ownerId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (_, Track hidden) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await ScanAsync(track.Id, AiScanPrediction.HumanMade, 92, Now);
        await ScanAsync(hidden.Id, AiScanPrediction.PureAi, 92, Now);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).HideAiScore("Checking a re-upload", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(ownerId, "creator");

        // PD70: before any flag, both say Scored.
        (await CreatorAsync(client, track.Id, owner)).ListenerState.Should().Be("Scored");

        Guid flagId = await FlagAsync(track.Id);
        CreatorAiDetectionResponse during = await CreatorAsync(client, track.Id, owner);
        during.ListenerState.Should().Be("UnderReview").And.Be((await PublicAsync(client, track.Slug)).Detection.State);
        during.Public.State.Should().Be("Scored", "the creator keeps the full figures (PD67)");
        during.Public.AiInvolvementPercent.Should().Be(25);
        during.ProbabilityAi.Should().Be(12);
        during.Confidence.Should().Be(92);

        await ResolveAsync(flagId);
        CreatorAiDetectionResponse after = await CreatorAsync(client, track.Id, owner);
        after.ListenerState.Should().Be("Reviewed").And.Be((await PublicAsync(client, track.Slug)).Detection.State);
        after.Public.State.Should().Be("Scored");

        CreatorAiDetectionResponse h = await CreatorAsync(client, hidden.Id, owner);
        h.ListenerState.Should().Be("Hidden").And.Be((await PublicAsync(client, hidden.Slug)).Detection.State);
        h.Public.State.Should().Be("Scored", "the creator still sees a hidden score");
        h.HiddenByAdmin.Should().BeTrue();

        // Another creator still gets 404 on the read.
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}/ai-detection", ApiTestHost.Token(intruder, "creator")))
            .StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);
    }
}
