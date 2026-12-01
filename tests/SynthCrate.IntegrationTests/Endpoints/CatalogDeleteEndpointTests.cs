using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Plays;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D19 P1 (PD31): creators and admins delete tracks and releases. A delete is a soft delete in one action (DL1); the
/// public page answers 410 (DL5); caches, chart rebuilds and sitemaps follow (DL6); history stays (DL4); a creator is
/// refused while moderation is open (DL2); another creator gets 404; the deletes are audited (DL8).
/// </summary>
[Collection("Database")]
public class CatalogDeleteEndpointTests(DatabaseFixture fixture)
{
    private async Task<(IHost Host, RecordingCatalogCache Cache, IJobScheduler Jobs)> StartAsync()
    {
        RecordingCatalogCache cache = new();
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        IHost host = await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCreatorCatalogEndpoints();
            e.MapCatalogEndpoints();
            e.MapSeoEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns("https://synthcrate.test");
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(cache);
            services.AddSingleton(jobs);
            services.AddScoped<CatalogChangeEffects>();
            services.AddOptions<SeoOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, cache, jobs);
    }

    private static string TrackUrl(Guid id) => $"/api/v1/creator/tracks/{id}";
    private static string ReleaseUrl(Guid id) => $"/api/v1/creator/releases/{id}";

    private async Task<T> ReloadAsync<T>(Guid id) where T : AuditedEntity
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Set<T>().IgnoreQueryFilters().SingleAsync(x => x.Id == id);
    }

    private async Task MutateAsync(Func<AppDbContext, Task> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Owner_DeletesADraftTrack_ItIsSoftDeleted_AndAudited()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), ApiTestHost.Token(userId, "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReloadAsync<Track>(track.Id)).DeletedAt.Should().NotBeNull();
        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogEntry audit = await db.AuditLogEntries.SingleAsync(a => a.TargetId == track.Id);
        audit.Action.Should().Be(CatalogDeleteAudit.TrackDeleted);
        using JsonDocument metadata = JsonDocument.Parse(audit.Metadata);
        metadata.RootElement.GetProperty("previousStatus").GetString().Should().Be(nameof(TrackStatus.Processed));
        // Deleting it again: the filter hides it, so 404.
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), ApiTestHost.Token(userId, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Owner_DeletesAPublishedTrack_ThePublicPageIs410_CachesGo_ChartsAndSitemapsAreRebuilt_QuotaFrees_HistoryStays()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        // A second, published track on the release with a 5 MB original (the storage quota counts it).
        Track track = new(release.Id, artist.Id, "With audio", CatalogSeed.Unique("track"), null);
        track.AttachOriginal($"audio/original/{track.Id:N}/{Guid.NewGuid():N}.wav", "audio/wav", 5_000_000, false, DateTime.UtcNow);
        track.BeginProcessing(DateTime.UtcNow);
        track.MarkProcessed(DateTime.UtcNow);
        CatalogSeed.AttachProvenance(track, userId);
        track.Publish(DateTime.UtcNow, CatalogSeed.KnownVersions);
        await MutateAsync(async db =>
        {
            db.Tracks.Add(track);
            await Task.CompletedTask;
            db.PlayEvents.Add(new PlayEvent(track.Id, Guid.NewGuid(), "dev", "ip", 1, UaClass.Browser, PlaySource.Web, 60_000, 180_000,
                DateTime.UtcNow, DateTime.UtcNow, Guid.NewGuid(), null));
            db.TrackPlayDailyAggregates.Add(new TrackPlayDailyAggregate(track.Id, DateOnly.FromDateTime(DateTime.UtcNow), 3, 2, 2));
            ChartSnapshot snapshot = new(ChartType.OverallTop100, null, ChartPeriodType.Weekly, new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29), 1, DateTime.UtcNow);
            db.ChartSnapshots.Add(snapshot);
            db.ChartSnapshotEntries.Add(new ChartSnapshotEntry(snapshot.Id, 1, track.Id, 10m, 2, null));
            db.TrackAiScans.Add(new TrackAiScan(track.Id, AiScanTrigger.Upload, "test", DateTime.UtcNow));
        });
        (IHost host, RecordingCatalogCache cache, IJobScheduler jobs) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        long StorageUsed(CreatorQuotaResponse q) => q.Items.Single(i => i.Key == "storage_bytes_total").Used;
        CreatorQuotaResponse before = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/upload-quota", token)).Content.ReadFromJsonAsync<CreatorQuotaResponse>())!;

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), token)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        HttpResponseMessage page = await client.GetAsync($"/api/v1/tracks/{track.Slug}");
        page.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await ApiTestHost.ReadMessageAsync(page)).Should().Be(CatalogDeleteMessages.TrackGone);
        (await client.GetAsync($"/api/v1/public/seo/track/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone);
        cache.Removed.Should().Contain(CatalogCacheKeys.ForTrack(track.Slug)).And.Contain(CatalogCacheKeys.ForRelease(release.Slug))
            .And.Contain(CatalogCacheKeys.ForCreator(artist.Slug!)).And.Contain(CatalogCacheKeys.ForCharts());
        jobs.Received(1).EnqueueChartRebuildForTrack(track.Id);
        jobs.Received(1).EnqueueSitemapRegeneration(Arg.Is<string[]>(t => t.Contains(SitemapTypes.Tracks) && t.Contains(SitemapTypes.Releases)));
        CreatorQuotaResponse after = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/upload-quota", token)).Content.ReadFromJsonAsync<CreatorQuotaResponse>())!;
        StorageUsed(after).Should().Be(StorageUsed(before) - 5_000_000);

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.PlayEvents.CountAsync(p => p.TrackId == track.Id)).Should().Be(1);
        (await db.TrackPlayDailyAggregates.CountAsync(a => a.TrackId == track.Id)).Should().Be(1);
        (await db.ChartSnapshotEntries.CountAsync(e => e.TrackId == track.Id)).Should().Be(1);
        (await db.TrackAiScans.CountAsync(s => s.TrackId == track.Id)).Should().Be(1);
        // The original stays in storage for the restore window (DL3): the key is still on the row.
        (await ReloadAsync<Track>(track.Id)).OriginalObjectKey.Should().NotBeNull();
    }

    [Fact]
    public async Task Owner_DeletesARelease_AllItsTracksGoWithIt_AtTheSameInstant_AndThePageIs410()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track first) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track second = new(release.Id, artist.Id, "Second", CatalogSeed.Unique("track"), null);
        await MutateAsync(db => { db.Tracks.Add(second); return Task.CompletedTask; });
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, ReleaseUrl(release.Id), ApiTestHost.Token(userId, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        Release r = await ReloadAsync<Release>(release.Id);
        r.DeletedAt.Should().NotBeNull();
        (await ReloadAsync<Track>(first.Id)).DeletedAt.Should().Be(r.DeletedAt);
        (await ReloadAsync<Track>(second.Id)).DeletedAt.Should().Be(r.DeletedAt);
        HttpResponseMessage page = await client.GetAsync($"/api/v1/releases/{release.Slug}");
        page.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await ApiTestHost.ReadMessageAsync(page)).Should().Be(CatalogDeleteMessages.ReleaseGone);
        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogEntry audit = await db.AuditLogEntries.SingleAsync(a => a.TargetId == release.Id);
        audit.Action.Should().Be(CatalogDeleteAudit.ReleaseDeleted);
        using JsonDocument metadata = JsonDocument.Parse(audit.Metadata);
        metadata.RootElement.GetProperty("trackCount").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task AnotherCreator_Gets404_OnBothRoutes_AndNothingIsDeleted()
    {
        Artist victim = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, victim);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, ReleaseUrl(release.Id), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await ReloadAsync<Track>(track.Id)).DeletedAt.Should().BeNull();
        (await ReloadAsync<Release>(release.Id)).DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Listener_IsRefusedByThePolicy_AndASuspendedOwner_Gets403()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId, suspended: true);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), ApiTestHost.Token(Guid.NewGuid(), "listener")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        HttpResponseMessage suspended = await ApiTestHost.SendAsync(client, HttpMethod.Delete, ReleaseUrl(release.Id), ApiTestHost.Token(userId, "creator"));
        suspended.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.ReadMessageAsync(suspended)).Should().Be(CatalogOwnershipGuard.SuspendedMessage);
        (await ReloadAsync<Release>(release.Id)).DeletedAt.Should().BeNull();
    }

    public static TheoryData<string> Blocks => new() { "taken down", "open report", "unresolved flag", "release report" };

    [Theory]
    [MemberData(nameof(Blocks))]
    public async Task UnderModeration_TheCreatorIsRefusedWith409_ButAnAdminCanDelete(string block)
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await MutateAsync(async db =>
        {
            switch (block)
            {
                case "taken down":
                    (await db.Tracks.SingleAsync(t => t.Id == track.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
                    break;
                case "open report":
                    db.ContentReports.Add(ContentReport.File(ModerationTargetType.Track, track.Id, ReportReason.HatefulContent, null, null, null,
                        true, "This is my work.", null, null, "iphash", "devhash", DateTime.UtcNow));
                    break;
                case "unresolved flag":
                    db.ModerationFlags.Add(new ModerationFlag(ModerationFlagType.DuplicateAudio, ModerationTargetType.Track, track.Id, "dup", DateTime.UtcNow));
                    break;
                default:
                    db.ContentReports.Add(ContentReport.File(ModerationTargetType.Release, release.Id, ReportReason.HatefulContent, null, null, null,
                        true, "This is my work.", null, null, "iphash", "devhash", DateTime.UtcNow));
                    break;
            }
        });
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = block == "release report" ? ReleaseUrl(release.Id) : TrackUrl(track.Id);

        HttpResponseMessage refused = await ApiTestHost.SendAsync(client, HttpMethod.Delete, url, ApiTestHost.Token(userId, "creator"));
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict, block);
        (await ApiTestHost.ReadMessageAsync(refused)).Should().Be(
            block == "release report" ? CatalogDeleteMessages.ReleaseBlocked : CatalogDeleteMessages.TrackBlocked);

        // The owner's track page explains it (the Delete button's replacement).
        if (block != "release report")
        {
            CreatorTrackResponse owned = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, TrackUrl(track.Id), ApiTestHost.Token(userId, "creator")))
                .Content.ReadFromJsonAsync<CreatorTrackResponse>())!;
            owned.DeleteBlockedReason.Should().Be(CatalogDeleteMessages.TrackBlocked);
        }

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, url, ApiTestHost.Token(Guid.NewGuid(), "admin")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent, block);
    }

    [Fact]
    public async Task Admin_CanDeleteAnyCreatorsTrack()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(track.Id), ApiTestHost.Token(Guid.NewGuid(), "admin")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReloadAsync<Track>(track.Id)).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ADeletedTracksSlugStaysReserved_ANewTrackWithTheSameTitleGetsAnotherSlug()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        string title = $"Reserved {Guid.NewGuid():N}"[..20];
        CreatorReleaseResponse release = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/releases", token,
            new CreateReleaseRequest("R"))).Content.ReadFromJsonAsync<CreatorReleaseResponse>())!;
        CreatorTrackResponse first = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", token,
            new CreateTrackRequest(release.Id, title, null))).Content.ReadFromJsonAsync<CreatorTrackResponse>())!;

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, TrackUrl(first.Id), token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        CreatorTrackResponse second = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", token,
            new CreateTrackRequest(release.Id, title, null))).Content.ReadFromJsonAsync<CreatorTrackResponse>())!;

        second.Slug.Should().NotBe(first.Slug);
    }
}
