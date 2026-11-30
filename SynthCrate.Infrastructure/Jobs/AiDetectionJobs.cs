using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// Drains pending AI-detection scans under the vendor quota (AI detection P2.2), every minute, one run at a time.
/// Each scan: load the track (a soft-deleted one or one with no original is skipped), reserve a request, presign the
/// original for <c>PresignedUrlTtlMinutes</c>, call the detector, apply the outcome, raise the mismatch flags, and save
/// after <b>each</b> scan so a crash loses at most one. A 429 also pauses every call until the vendor's window ends.
/// While detection is disabled or not configured (no key, or no R2) scans stay pending. Detection never gates or
/// ranks anything (AD6). Exactly one Information line per run; the presigned URL is never logged.
/// </summary>
[DisableConcurrentExecution(timeoutInSeconds: 120)]
public class AiDetectionDispatchJob(
    IAppDbContext db,
    IAiMusicDetector detector,
    IAudioStorage audio,
    IAiDetectionQuota quota,
    IOptions<AiDetectionOptions> options,
    TimeProvider clock,
    ILogger<AiDetectionDispatchJob> logger)
{
    internal static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(10);

    public async Task RunAsync(CancellationToken ct = default)
    {
        AiDetectionOptions o = options.Value;
        if (!o.Enabled)
        {
            logger.LogInformation("AiDetectionDispatchJob: disabled");
            return;
        }
        if (!detector.IsConfigured || !audio.IsConfigured)
        {
            int waiting = await db.TrackAiScans.CountAsync(s => s.Status == AiScanStatus.Pending, ct);
            logger.LogInformation("AiDetectionDispatchJob: not configured, {Pending} pending", waiting);
            return;
        }

        DateTime now = clock.GetUtcNow().UtcDateTime;
        await RecoverStuckAsync(o, now, ct);

        List<TrackAiScan> due = await db.TrackAiScans
            .Where(s => s.Status == AiScanStatus.Pending && (s.NextAttemptAt == null || s.NextAttemptAt <= now))
            .OrderBy(s => s.Priority).ThenBy(s => s.RequestedAt)
            .Take(Math.Max(1, o.Limits.PerMinute))
            .ToListAsync(ct);

        int completed = 0, retry = 0, failed = 0, skipped = 0, throttled = 0;
        for (int i = 0; i < due.Count; i++)
        {
            TrackAiScan scan = due[i];
            now = clock.GetUtcNow().UtcDateTime;
            Track? track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == scan.TrackId, ct);
            if (track?.OriginalObjectKey is null)
            {
                scan.Skip(AiScanFailureCodes.OriginalMissing, now);
                await db.SaveChangesAsync(ct);
                skipped++;
                continue;
            }
            if (!await quota.TryReserveAsync(o.Limits, now, ct))
            {
                throttled = due.Count - i;
                break;
            }

            scan.Start(now);
            await db.SaveChangesAsync(ct);

            AiDetectionOutcome outcome;
            try
            {
                string url = await audio.GeneratePresignedReadUrlAsync(track.OriginalObjectKey, TimeSpan.FromMinutes(o.PresignedUrlTtlMinutes), ct);
                outcome = await detector.DetectAsync(new Uri(url, UriKind.RelativeOrAbsolute), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                outcome = new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null);
            }

            now = clock.GetUtcNow().UtcDateTime;
            switch (outcome)
            {
                case AiDetectionOutcome.Success success:
                    scan.Complete(success.Result, o.ChunkAiThreshold, now);
                    await quota.RecordVendorUsageAsync(success.Result.RemainingDaily, success.Result.RemainingMonthly, ct);
                    await RaiseFlagsAsync(scan, o, now, ct);
                    completed++;
                    break;
                case AiDetectionOutcome.PermanentFailure permanent:
                    scan.FailPermanent(permanent.Code, now);
                    failed++;
                    break;
                case AiDetectionOutcome.RetryableFailure retryable:
                    scan.FailRetryable(retryable.Code, AiDetectionBackoff.NextAttempt(now, scan.Attempts, retryable.RetryAfter), o.MaxAttempts, now);
                    if (scan.Status == AiScanStatus.Failed) failed++; else retry++;
                    if (retryable.Code == AiScanFailureCodes.RateLimited)
                        await quota.PauseUntilAsync(now + (retryable.RetryAfter ?? TimeSpan.FromMinutes(1)), now, ct);
                    break;
            }
            await db.SaveChangesAsync(ct);

            if (outcome is AiDetectionOutcome.RetryableFailure { Code: AiScanFailureCodes.RateLimited })
            {
                throttled = due.Count - i - 1;
                break;
            }
        }

        logger.LogInformation(
            "AiDetectionDispatchJob checked {N} scan(s): {Completed} completed, {Retry} to retry, {Failed} failed, {Skipped} skipped, {Throttled} throttled",
            due.Count, completed, retry, failed, skipped, throttled);
    }

    /// <summary>A scan left <c>Running</c> for 10 minutes (the process died mid-call) goes back to <c>Pending</c>.</summary>
    private async Task RecoverStuckAsync(AiDetectionOptions o, DateTime now, CancellationToken ct)
    {
        DateTime cutoff = now - StuckAfter;
        List<TrackAiScan> stuck = await db.TrackAiScans
            .Where(s => s.Status == AiScanStatus.Running && s.StartedAt != null && s.StartedAt < cutoff)
            .ToListAsync(ct);
        if (stuck.Count == 0) return;
        foreach (TrackAiScan scan in stuck) scan.RecoverStuck(o.MaxAttempts, now);
        await db.SaveChangesAsync(ct);
    }

    private async Task RaiseFlagsAsync(TrackAiScan scan, AiDetectionOptions o, DateTime now, CancellationToken ct)
    {
        VocalsMode? declared = await db.TrackProvenances.AsNoTracking()
            .Where(p => p.TrackId == scan.TrackId && p.GeneratorId != Guid.Empty)
            .Select(p => (VocalsMode?)p.VocalsMode)
            .FirstOrDefaultAsync(ct);
        List<ModerationFlagType> open = await db.ModerationFlags.AsNoTracking()
            .Where(f => f.TargetType == ModerationTargetType.Track && f.TargetId == scan.TrackId && f.Status == ModerationFlagStatus.Open)
            .Select(f => f.Type)
            .ToListAsync(ct);
        foreach (ModerationFlag flag in AiScanFlagRules.Evaluate(scan, declared, open, o, now))
            db.ModerationFlags.Add(flag);
    }
}

/// <summary>
/// Queues the periodic catalog rescan (AI detection P2.3, AD4), daily. In scope (O6): <c>Published</c> and
/// <c>Processed</c> tracks with an original, not soft-deleted. A track is queued when its latest completed scan is older
/// than <c>RescanIntervalDays</c>, or it has none, and it has no open scan. Requests are cheap rows; the dispatcher
/// drains them under quota. The first sweep after deploy is the backfill. Batches of 500; one Information line per run.
/// </summary>
[DisableConcurrentExecution(timeoutInSeconds: 600)]
public class AiDetectionRescanSweepJob(
    IAppDbContext db,
    IOptions<AiDetectionOptions> options,
    TimeProvider clock,
    ILogger<AiDetectionRescanSweepJob> logger)
{
    internal const int BatchSize = 500;

    public async Task RunAsync(CancellationToken ct = default)
    {
        AiDetectionOptions o = options.Value;
        if (!o.Enabled)
        {
            logger.LogInformation("AiDetectionRescanSweepJob: disabled");
            return;
        }

        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime cutoff = now.AddDays(-o.RescanIntervalDays);
        IQueryable<Track> inScope = db.Tracks.AsNoTracking()
            .Where(t => (t.Status == TrackStatus.Published || t.Status == TrackStatus.Processed) && t.OriginalObjectKey != null);

        int total = await inScope.CountAsync(ct);
        int alreadyQueued = await inScope.CountAsync(t => db.TrackAiScans.Any(s => s.TrackId == t.Id
            && (s.Status == AiScanStatus.Pending || s.Status == AiScanStatus.Running)), ct);

        // Each saved batch gives its tracks an open scan, so the next query no longer returns them: no cursor needed.
        int queued = 0;
        while (true)
        {
            List<Guid> batch = await inScope
                .Where(t => !db.TrackAiScans.Any(s => s.TrackId == t.Id
                    && (s.Status == AiScanStatus.Pending || s.Status == AiScanStatus.Running
                        || (s.Status == AiScanStatus.Completed && s.CompletedAt >= cutoff))))
                .OrderBy(t => t.Id)
                .Select(t => t.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (Guid trackId in batch)
                db.TrackAiScans.Add(new TrackAiScan(trackId, AiScanTrigger.Rescan, AiScanRequester.DefaultVendor, now));
            await db.SaveChangesAsync(ct);
            queued += batch.Count;
            if (batch.Count < BatchSize) break;
        }

        logger.LogInformation("AiDetectionRescanSweepJob checked {N} track(s): {M} queued, {Open} already queued",
            total, queued, alreadyQueued);
    }
}
