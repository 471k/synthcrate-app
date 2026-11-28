using Hangfire;
using Hangfire.Storage;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Plays;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>Runs the fraud sweep (risk-areas P4.4) until the queue is empty or ten batches are done. One line per run.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 600)]
public class PlayFraudSweepJob(PlayFraudSweeper sweeper, ILogger<PlayFraudSweepJob> logger)
{
    private const int MaxBatchesPerRun = 10;

    public async Task RunAsync(CancellationToken ct = default)
    {
        int processed = 0, excluded = 0;
        for (int i = 0; i < MaxBatchesPerRun; i++)
        {
            PlaySweepResult result = await sweeper.SweepAsync(ct);
            processed += result.Processed;
            excluded += result.Excluded;
            if (result.Processed == 0) break;
        }
        logger.LogInformation("PlayFraudSweepJob: {Processed} play events judged, {Excluded} excluded", processed, excluded);
    }
}

/// <summary>Recomputes yesterday's and today's daily aggregates (risk-areas P4.5). One line per run.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 600)]
public class PlayAggregationJob(PlayAggregator aggregator, TimeProvider clock, ILogger<PlayAggregationJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        DateOnly today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        int rows = await aggregator.AggregateAsync(today.AddDays(-1), today, ct);
        logger.LogInformation("PlayAggregationJob: {Rows} aggregate rows written for {From} to {To}", rows, today.AddDays(-1), today);
    }
}

/// <summary>Deletes play events past <c>Retention:PlayEventDays</c> (F1). Unset: deletes nothing and says so.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 1800)]
public class PlayEventRetentionPurgeJob(PlayRetentionPurger purger, ILogger<PlayEventRetentionPurgeJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        int? deleted = await purger.PurgeAsync(ct);
        if (deleted is null)
            logger.LogInformation("PlayEventRetentionPurgeJob: retention not configured: 0 deleted");
        else
            logger.LogInformation("PlayEventRetentionPurgeJob: {Deleted} play events deleted", deleted);
    }
}

/// <summary>Computes the weekly charts daily (risk-areas P4.6): the week in progress, or on Mondays the week just ended.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 1800)]
public class ChartComputeJob(ChartComputer charts, JobStorage storage, ILogger<ChartComputeJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        // Hangfire locks [DisableConcurrentExecution] per job method, so the compute and rebuild jobs share a named
        // lock too: two snapshot writers would otherwise read the same current snapshot and version.
        using IStorageConnection connection = storage.GetConnection();
        using IDisposable chartLock = connection.AcquireDistributedLock(ChartComputer.LockResource, ChartJobLock.Timeout);
        DateOnly week = charts.LiveWeekStart();
        int written = await charts.ComputeAsync(week, ct);
        logger.LogInformation("ChartComputeJob: {Snapshots} snapshots written for the week of {WeekStart}", written, week);
    }
}

/// <summary>Recomputes the charts that rank a track after it stops being visible (takedown, hide, suspension) or comes back.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 1800)]
public class ChartSnapshotRebuildJob(ChartComputer charts, JobStorage storage, ILogger<ChartSnapshotRebuildJob> logger)
{
    public async Task RunAsync(Guid trackId, CancellationToken ct = default)
    {
        using IStorageConnection connection = storage.GetConnection();
        using IDisposable chartLock = connection.AcquireDistributedLock(ChartComputer.LockResource, ChartJobLock.Timeout);
        int written = await charts.RebuildForTrackAsync(trackId, ct);
        logger.LogInformation("ChartSnapshotRebuildJob {TrackId}: {Snapshots} snapshots written", trackId, written);
    }
}

/// <summary>How long a chart job waits for <see cref="ChartComputer.LockResource"/> (a compute can take minutes).</summary>
internal static class ChartJobLock
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);
}
