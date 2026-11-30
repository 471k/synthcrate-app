using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services.AiDetection;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// AI detection P2 against the real database with the fake detector: an upload requests one scan, the dispatcher
/// completes scans under quota and handles 429, 400 and "not configured", the sweep queues due tracks, a stuck scan is
/// recovered, and each job writes one Information line. The quota is an in-memory double with the Redis store's rules
/// (neither this suite nor CI has Redis; the Redis store itself is unit-tested). The shared database holds other
/// tests' scans too, so each test marks every pending scan it did not create as done before it runs the dispatcher.
/// </summary>
[Collection("Database")]
public class AiDetectionJobTests(DatabaseFixture fixture)
{
    private sealed class MemoryQuota : IAiDetectionQuota
    {
        public int Used;
        public DateTime? PausedUntil;

        public Task<bool> TryReserveAsync(AiDetectionLimits limits, DateTime now, CancellationToken ct)
        {
            if (PausedUntil > now || Used >= limits.PerMinute || Used >= limits.PerDay || Used >= limits.PerMonth) return Task.FromResult(false);
            Used++;
            return Task.FromResult(true);
        }

        public Task PauseUntilAsync(DateTime until, DateTime now, CancellationToken ct) { PausedUntil = until; return Task.CompletedTask; }
        public Task RecordVendorUsageAsync(int? remainingDaily, int? remainingMonthly, CancellationToken ct) => Task.CompletedTask;
        public Task<AiDetectionQuotaSnapshot> GetSnapshotAsync(DateTime now, CancellationToken ct) =>
            Task.FromResult(new AiDetectionQuotaSnapshot(Used, Used, Used, PausedUntil, null, null));
    }

    private sealed class Logs<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
        public IEnumerable<string> Info => Entries.Where(e => e.Level == LogLevel.Information).Select(e => e.Message);
    }

    private readonly InMemoryAudioStorage _r2 = new();
    private readonly FakeAiMusicDetector _detector = new();
    private readonly MemoryQuota _quota = new();

    private async Task<Track> TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus? publish = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: publish == SynthCrate.Domain.Enums.TrackStatus.Published);
        await using AppDbContext db = fixture.CreateDbContext();
        Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
        string key = $"audio/original/{track.Id:N}/x.flac";
        db.Entry(row).Property(t => t.OriginalObjectKey).CurrentValue = key;
        _r2.Put(key, [1, 2, 3]);
        await db.SaveChangesAsync();
        return row;
    }

    /// <summary>Closes every open scan in the shared database, so the dispatcher sees only this test's rows.</summary>
    private async Task IsolateAsync()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        foreach (TrackAiScan s in await db.TrackAiScans.Where(s => s.Status == AiScanStatus.Pending || s.Status == AiScanStatus.Running).ToListAsync())
            s.Skip("test_isolation", DateTime.UtcNow);
        await db.SaveChangesAsync();
    }

    private async Task<TrackAiScan> RequestAsync(Guid trackId, AiScanTrigger trigger = AiScanTrigger.Upload, DateTime? at = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        TrackAiScan scan = await new AiScanRequester(db).RequestAsync(trackId, trigger, at ?? DateTime.UtcNow, default);
        await db.SaveChangesAsync();
        return scan;
    }

    private async Task<Logs<AiDetectionDispatchJob>> DispatchAsync(AiDetectionOptions? options = null, IAudioStorage? r2 = null)
    {
        Logs<AiDetectionDispatchJob> logs = new();
        await using AppDbContext db = fixture.CreateDbContext();
        await new AiDetectionDispatchJob(db, _detector, r2 ?? _r2, _quota, Options.Create(options ?? new AiDetectionOptions()), TimeProvider.System, logs).RunAsync();
        return logs;
    }

    private async Task<TrackAiScan> ScanAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.TrackAiScans.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    [Fact]
    public async Task AnUpload_ThroughHashOriginalJob_CreatesExactlyOneUploadScan_AndARejectedDuplicateCreatesNone()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track first) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        (_, Track copy) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: false);
        byte[] bytes = Guid.NewGuid().ToByteArray();
        foreach (Track t in new[] { first, copy })
        {
            await using AppDbContext db = fixture.CreateDbContext();
            Track row = await db.Tracks.SingleAsync(x => x.Id == t.Id);
            db.Entry(row).Property(x => x.Status).CurrentValue = SynthCrate.Domain.Enums.TrackStatus.Uploaded;
            string key = $"audio/original/{t.Id:N}/x.flac";
            _r2.Put(key, bytes);
            row.AttachOriginal(key, "audio/flac", bytes.Length, true, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        foreach (Guid id in new[] { first.Id, copy.Id })
        {
            await using AppDbContext db = fixture.CreateDbContext();
            await new HashOriginalJob(db, _r2, Substitute.For<IAudioProcessingGateway>(), Options.Create(new UploadOptions()),
                new AiScanRequester(db), Options.Create(new AiDetectionOptions()), TimeProvider.System, NullLogger<HashOriginalJob>.Instance).RunAsync(id);
        }

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.TrackAiScans.Where(s => s.TrackId == first.Id).ToListAsync()).Should().ContainSingle()
            .Which.Trigger.Should().Be(AiScanTrigger.Upload);
        (await check.TrackAiScans.CountAsync(s => s.TrackId == copy.Id)).Should().Be(0);
    }

    [Fact]
    public async Task TheDispatcher_CompletesAScan_WritesTheAd5Fields_InPriorityOrder_AndLogsOneLine()
    {
        await IsolateAsync();
        Track rescanned = await TrackWithOriginalAsync();
        Track uploaded = await TrackWithOriginalAsync();
        TrackAiScan low = await RequestAsync(rescanned.Id, AiScanTrigger.Rescan, DateTime.UtcNow.AddMinutes(-5));
        TrackAiScan high = await RequestAsync(uploaded.Id, AiScanTrigger.Upload);
        List<Guid> order = [];
        _detector.Behavior = url => { order.Add(url.ToString().Contains(uploaded.Id.ToString("N")) ? uploaded.Id : rescanned.Id); return FakeAiMusicDetector.DefaultFor(url); };

        Logs<AiDetectionDispatchJob> logs = await DispatchAsync();

        order.Should().Equal(uploaded.Id, rescanned.Id);
        TrackAiScan done = await ScanAsync(high.Id);
        done.Status.Should().Be(AiScanStatus.Completed);
        done.WindowCount.Should().Be(12);
        done.AiInvolvementPercent.Should().Be(TrackAiScan.InvolvementPercent(done.AiWindowCount!.Value, 12));
        done.ChunkThresholdUsed.Should().Be(50);
        done.Attempts.Should().Be(1);
        (await ScanAsync(low.Id)).Status.Should().Be(AiScanStatus.Completed);
        logs.Info.Should().ContainSingle().Which.Should().Contain("checked 2 scan(s): 2 completed");
    }

    [Fact]
    public async Task QuotaExhaustion_LeavesTheRestPending_AndLogsThrottled()
    {
        await IsolateAsync();
        List<TrackAiScan> scans = [];
        for (int i = 0; i < 3; i++) scans.Add(await RequestAsync((await TrackWithOriginalAsync()).Id));

        Logs<AiDetectionDispatchJob> logs = await DispatchAsync(new AiDetectionOptions { Limits = new AiDetectionLimits { PerMinute = 10, PerDay = 1, PerMonth = 100 } });

        List<AiScanStatus> statuses = [];
        foreach (TrackAiScan s in scans) statuses.Add((await ScanAsync(s.Id)).Status);
        statuses.Count(s => s == AiScanStatus.Completed).Should().Be(1);
        statuses.Count(s => s == AiScanStatus.Pending).Should().Be(2);
        logs.Info.Should().ContainSingle().Which.Should().Contain("1 completed").And.Contain("2 throttled");
    }

    [Fact]
    public async Task A429_SetsThePause_AndTheNextRunSendsNothing()
    {
        await IsolateAsync();
        TrackAiScan a = await RequestAsync((await TrackWithOriginalAsync()).Id);
        TrackAiScan b = await RequestAsync((await TrackWithOriginalAsync()).Id);
        _detector.Behavior = _ => new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.RateLimited, TimeSpan.FromMinutes(5));

        await DispatchAsync();
        _detector.Calls.Should().Be(1, "the 429 stops the run");
        _quota.PausedUntil.Should().BeAfter(DateTime.UtcNow.AddMinutes(4));
        TrackAiScan limited = await ScanAsync(a.Id) is { Attempts: 1 } first ? first : await ScanAsync(b.Id);
        limited.Status.Should().Be(AiScanStatus.Pending);
        limited.FailureCode.Should().Be(AiScanFailureCodes.RateLimited);

        _detector.Behavior = null;
        Logs<AiDetectionDispatchJob> second = await DispatchAsync();
        _detector.Calls.Should().Be(1, "the pause holds every call");
        second.Info.Should().ContainSingle().Which.Should().Contain("0 completed");
    }

    [Fact]
    public async Task APermanent400_FailsWithoutRetry()
    {
        await IsolateAsync();
        TrackAiScan scan = await RequestAsync((await TrackWithOriginalAsync()).Id);
        _detector.Behavior = _ => new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.TooShort);

        await DispatchAsync();
        await DispatchAsync();

        TrackAiScan failed = await ScanAsync(scan.Id);
        failed.Status.Should().Be(AiScanStatus.Failed);
        failed.FailureCode.Should().Be(AiScanFailureCodes.TooShort);
        failed.Attempts.Should().Be(1);
        _detector.Calls.Should().Be(1);
    }

    [Fact]
    public async Task NotConfigured_KeepsScansPending_AndSaysSo()
    {
        await IsolateAsync();
        TrackAiScan scan = await RequestAsync((await TrackWithOriginalAsync()).Id);
        _detector.IsConfigured = false;

        Logs<AiDetectionDispatchJob> logs = await DispatchAsync();

        (await ScanAsync(scan.Id)).Status.Should().Be(AiScanStatus.Pending);
        _detector.Calls.Should().Be(0);
        logs.Info.Should().ContainSingle().Which.Should().Contain("not configured, 1 pending");

        Logs<AiDetectionDispatchJob> disabled = await DispatchAsync(new AiDetectionOptions { Enabled = false });
        disabled.Info.Should().ContainSingle().Which.Should().Contain("disabled");
    }

    [Fact]
    public async Task AScanStuckRunning_ForTenMinutes_IsRecoveredAndRun()
    {
        await IsolateAsync();
        TrackAiScan scan = await RequestAsync((await TrackWithOriginalAsync()).Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            TrackAiScan row = await db.TrackAiScans.SingleAsync(s => s.Id == scan.Id);
            row.Start(DateTime.UtcNow.AddMinutes(-11));
            await db.SaveChangesAsync();
        }

        await DispatchAsync();

        TrackAiScan recovered = await ScanAsync(scan.Id);
        recovered.Status.Should().Be(AiScanStatus.Completed);
        recovered.Attempts.Should().Be(2, "the interrupted call counted as an attempt");
    }

    [Fact]
    public async Task AFlagIsRaised_WhenTheVocalsContradictTheDeclaration()
    {
        await IsolateAsync();
        Track track = await TrackWithOriginalAsync();
        TrackAiScan scan = await RequestAsync(track.Id);
        // The seed declares synthetic vocals; a human-sounding vocal stem contradicts it.
        _detector.Behavior = _ => new AiDetectionOutcome.Success(new AiDetectionResult("v4.3", "full", 60, null, 40, 70,
            AiScanPrediction.ProcessedAi, null, 5, 60, [new AiDetectionWindow(0, 60, 20)], "{}"));

        await DispatchAsync();

        await using AppDbContext db = fixture.CreateDbContext();
        ModerationFlag flag = (await db.ModerationFlags.Where(f => f.TargetId == track.Id).ToListAsync()).Should().ContainSingle().Subject;
        flag.Type.Should().Be(ModerationFlagType.AiVocalsDeclarationMismatch);
        flag.Detail.Should().Contain(scan.Id.ToString());
    }

    [Fact]
    public async Task TheSweep_QueuesDueTracks_SkipsFreshOnes_AndOutOfScopeStatuses()
    {
        Track due = await TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus.Published);
        Track fresh = await TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus.Published);
        Track old = await TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus.Published);
        Track hidden = await TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus.Published);
        Track noOriginal = await TrackWithOriginalAsync(SynthCrate.Domain.Enums.TrackStatus.Published);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            foreach ((Track t, int daysAgo) in new[] { (fresh, 2), (old, 40) })
            {
                TrackAiScan s = new(t.Id, AiScanTrigger.Upload, "ShLabs", DateTime.UtcNow.AddDays(-daysAgo));
                s.Start(DateTime.UtcNow.AddDays(-daysAgo));
                s.Complete(new AiDetectionResult(null, null, null, null, null, 90, null, null, null, null, [], "{}"), 50, DateTime.UtcNow.AddDays(-daysAgo));
                db.TrackAiScans.Add(s);
            }
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).Hide("x", DateTime.UtcNow);
            Track n = await db.Tracks.SingleAsync(t => t.Id == noOriginal.Id);
            db.Entry(n).Property(t => t.OriginalObjectKey).CurrentValue = null;
            await db.SaveChangesAsync();
        }

        Logs<AiDetectionRescanSweepJob> logs = new();
        await using (AppDbContext db = fixture.CreateDbContext())
            await new AiDetectionRescanSweepJob(db, Options.Create(new AiDetectionOptions()), TimeProvider.System, logs).RunAsync();

        await using AppDbContext check = fixture.CreateDbContext();
        async Task<int> OpenRescans(Guid id) => await check.TrackAiScans.CountAsync(s => s.TrackId == id && s.Trigger == AiScanTrigger.Rescan && s.Status == AiScanStatus.Pending);
        (await OpenRescans(due.Id)).Should().Be(1);
        (await OpenRescans(old.Id)).Should().Be(1);
        (await OpenRescans(fresh.Id)).Should().Be(0);
        (await OpenRescans(hidden.Id)).Should().Be(0);
        (await OpenRescans(noOriginal.Id)).Should().Be(0);
        logs.Entries.Where(e => e.Level == LogLevel.Information).Should().ContainSingle().Which.Message.Should().Contain("queued");

        // A second sweep queues nothing new: every due track now has an open scan.
        Logs<AiDetectionRescanSweepJob> again = new();
        await using (AppDbContext db = fixture.CreateDbContext())
            await new AiDetectionRescanSweepJob(db, Options.Create(new AiDetectionOptions()), TimeProvider.System, again).RunAsync();
        again.Info.Should().ContainSingle().Which.Should().Contain(": 0 queued");
    }
}
