using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Application.Plays;

/// <summary>What one sweep run did: rows judged and rows that ended up excluded (from counts or from charts).</summary>
public record PlaySweepResult(int Processed, int Excluded);

/// <summary>
/// The fraud sweep (risk-areas P4.4). Judges unprocessed <see cref="PlayEvent"/> rows oldest first and records **one
/// reason code per excluded play**, so a creator dispute can be answered. Rules, in order:
/// 1. a reason already set at ingestion stands (below threshold, implausible timing, token replay);
/// 2. <c>BotUserAgent</c> / <c>HeadlessClient</c> from the stored user-agent class;
/// 3. <c>TrackNotVisible</c> when the track is no longer publicly visible;
/// 4. <c>SelfPlay</c> when the listener is the track's creator;
/// 5. <c>DuplicateWithinWindow</c>: an earlier counted play of the same track by the same listener (the device when
///    anonymous) within <c>Plays:DedupeWindowMinutes</c>;
/// 6. velocity over the past hour: <c>VelocityAccount</c>, <c>VelocityDevice</c>, <c>VelocityIpRange</c>;
/// 7. the per-track, per-device daily cap (<c>Plays:MaxCountedPerTrackPerDevicePerDay</c>), recorded as
///    <c>DuplicateWithinWindow</c> (the reason list has no separate code; run report);
/// 8. chart-only: <c>EmbedNotCounted</c> / <c>AnonymousNotCounted</c> while the F7 switches are off. These plays still
///    count toward the track's play count.
/// Each row is saved as it is judged, so later rows see earlier verdicts. Idempotent: a processed row is never
/// re-judged (<see cref="PlayEvent.Process"/>). Every threshold is a placeholder (F8).
/// </summary>
public class PlayFraudSweeper(IAppDbContext db, IOptions<PlayOptions> playOptions, IOptions<ChartOptions> chartOptions, TimeProvider clock)
{
    private readonly Dictionary<Guid, (bool Visible, Guid? CreatorUserId)> _tracks = [];

    public async Task<PlaySweepResult> SweepAsync(CancellationToken ct)
    {
        PlayOptions opts = playOptions.Value;
        List<PlayEvent> batch = await db.PlayEvents
            .Where(e => e.ProcessedAt == null)
            .OrderBy(e => e.ReceivedAt)
            .Take(Math.Max(1, opts.SweepBatchSize))
            .ToListAsync(ct);

        int excluded = 0;
        foreach (PlayEvent play in batch)
        {
            PlayExclusionReason? reason = play.ExclusionReason is null ? await JudgeAsync(play, opts, ct) : null;
            play.Process(reason, clock.GetUtcNow().UtcDateTime);
            if (play.ExclusionReason is not null) excluded++;
            await db.SaveChangesAsync(ct);
        }
        return new PlaySweepResult(batch.Count, excluded);
    }

    private async Task<PlayExclusionReason?> JudgeAsync(PlayEvent play, PlayOptions opts, CancellationToken ct)
    {
        if (play.UaClass == UaClass.KnownBot) return PlayExclusionReason.BotUserAgent;
        if (play.UaClass == UaClass.Headless) return PlayExclusionReason.HeadlessClient;

        (bool visible, Guid? creatorUserId) = await TrackAsync(play.TrackId, ct);
        if (!visible) return PlayExclusionReason.TrackNotVisible;
        if (play.ListenerUserId is not null && play.ListenerUserId == creatorUserId) return PlayExclusionReason.SelfPlay;

        DateTime windowStart = play.ReceivedAt.AddMinutes(-opts.DedupeWindowMinutes);
        IQueryable<PlayEvent> counted = CountedBefore(play);
        bool duplicate = play.ListenerUserId is not null
            ? await counted.AnyAsync(e => e.TrackId == play.TrackId && e.ListenerUserId == play.ListenerUserId && e.ReceivedAt >= windowStart, ct)
            : await counted.AnyAsync(e => e.TrackId == play.TrackId && e.ListenerUserId == null && e.DeviceHash == play.DeviceHash && e.ReceivedAt >= windowStart, ct);
        if (duplicate) return PlayExclusionReason.DuplicateWithinWindow;

        DateTime hourAgo = play.ReceivedAt.AddHours(-1);
        IQueryable<PlayEvent> lastHour = db.PlayEvents.Where(e => e.Id != play.Id && e.ReceivedAt >= hourAgo && e.ReceivedAt <= play.ReceivedAt);
        if (play.ListenerUserId is not null
            && await lastHour.CountAsync(e => e.ListenerUserId == play.ListenerUserId, ct) >= opts.Velocity.PerAccountPerHour)
            return PlayExclusionReason.VelocityAccount;
        if (await lastHour.CountAsync(e => e.DeviceHash == play.DeviceHash, ct) >= opts.Velocity.PerDevicePerHour)
            return PlayExclusionReason.VelocityDevice;
        if (await lastHour.CountAsync(e => e.IpPrefixHash == play.IpPrefixHash, ct) >= opts.Velocity.PerIpPrefixPerHour)
            return PlayExclusionReason.VelocityIpRange;

        DateTime dayStart = play.ReceivedAt.Date;
        if (await counted.CountAsync(e => e.TrackId == play.TrackId && e.DeviceHash == play.DeviceHash && e.ReceivedAt >= dayStart, ct)
            >= opts.MaxCountedPerTrackPerDevicePerDay)
            return PlayExclusionReason.DuplicateWithinWindow;

        ChartOptions charts = chartOptions.Value;
        if (play.Source == PlaySource.Embed && !charts.CountEmbedPlays) return PlayExclusionReason.EmbedNotCounted;
        if (!play.IsAuthenticated && !charts.CountAnonymousPlays) return PlayExclusionReason.AnonymousNotCounted;
        return null;
    }

    /// <summary>Earlier, already-judged plays that count toward the play count (not excluded, or chart-only).</summary>
    private IQueryable<PlayEvent> CountedBefore(PlayEvent play) =>
        db.PlayEvents.Where(e => e.Id != play.Id
                              && e.ProcessedAt != null
                              && e.ReceivedAt <= play.ReceivedAt
                              && (e.ExclusionReason == null
                                  || e.ExclusionReason == PlayExclusionReason.AnonymousNotCounted
                                  || e.ExclusionReason == PlayExclusionReason.EmbedNotCounted));

    private async Task<(bool Visible, Guid? CreatorUserId)> TrackAsync(Guid trackId, CancellationToken ct)
    {
        if (_tracks.TryGetValue(trackId, out (bool, Guid?) cached)) return cached;
        var row = await db.Tracks.AsNoTracking().WherePubliclyVisible()
            .Where(t => t.Id == trackId)
            .Select(t => new { t.Artist.UserId })
            .FirstOrDefaultAsync(ct);
        (bool, Guid?) result = row is null ? (false, null) : (true, row.UserId);
        _tracks[trackId] = result;
        return result;
    }
}

/// <summary>
/// Daily aggregates (risk-areas P4.5), recomputed from processed events for a date range (the job does today and
/// yesterday). Qualified plays count toward the play count; chart-eligible plays have no exclusion at all; distinct
/// listeners are accounts, plus devices for anonymous plays. Exclusion counts per reason feed the admin inspector and
/// the creator's coarse categories. No identifiers are copied.
/// </summary>
public class PlayAggregator(IAppDbContext db)
{
    public async Task<int> AggregateAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        int written = 0;
        for (DateOnly day = from; day <= to; day = day.AddDays(1))
            written += await AggregateDayAsync(day, ct);
        return written;
    }

    private async Task<int> AggregateDayAsync(DateOnly day, CancellationToken ct)
    {
        DateTime start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime end = start.AddDays(1);
        IQueryable<PlayEvent> events = db.PlayEvents.AsNoTracking()
            .Where(e => e.ProcessedAt != null && e.ReceivedAt >= start && e.ReceivedAt < end);

        var qualified = await events
            .Where(e => e.ExclusionReason == null
                     || e.ExclusionReason == PlayExclusionReason.AnonymousNotCounted
                     || e.ExclusionReason == PlayExclusionReason.EmbedNotCounted)
            .GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var eligible = await events.Where(e => e.ExclusionReason == null)
            .GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var accounts = await events.Where(e => e.ExclusionReason == null && e.ListenerUserId != null)
            .GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Select(e => e.ListenerUserId).Distinct().Count() })
            .ToListAsync(ct);
        var devices = await events.Where(e => e.ExclusionReason == null && e.ListenerUserId == null)
            .GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Select(e => e.DeviceHash).Distinct().Count() })
            .ToListAsync(ct);
        var exclusions = await events.Where(e => e.ExclusionReason != null)
            .GroupBy(e => new { e.TrackId, e.ExclusionReason })
            .Select(g => new { g.Key.TrackId, g.Key.ExclusionReason, Count = g.Count() })
            .ToListAsync(ct);

        db.TrackPlayDailyAggregates.RemoveRange(await db.TrackPlayDailyAggregates.Where(a => a.Date == day).ToListAsync(ct));
        db.PlayExclusionDailyAggregates.RemoveRange(await db.PlayExclusionDailyAggregates.Where(a => a.Date == day).ToListAsync(ct));

        Dictionary<Guid, int> eligibleBy = eligible.ToDictionary(x => x.TrackId, x => x.Count);
        Dictionary<Guid, int> accountsBy = accounts.ToDictionary(x => x.TrackId, x => x.Count);
        Dictionary<Guid, int> devicesBy = devices.ToDictionary(x => x.TrackId, x => x.Count);
        foreach (var q in qualified)
        {
            db.TrackPlayDailyAggregates.Add(new TrackPlayDailyAggregate(
                q.TrackId, day, q.Count,
                eligibleBy.GetValueOrDefault(q.TrackId),
                accountsBy.GetValueOrDefault(q.TrackId) + devicesBy.GetValueOrDefault(q.TrackId)));
        }
        foreach (var x in exclusions)
            db.PlayExclusionDailyAggregates.Add(new PlayExclusionDailyAggregate(x.TrackId, day, x.ExclusionReason!.Value, x.Count));

        await db.SaveChangesAsync(ct);
        return qualified.Count + exclusions.Count;
    }
}

/// <summary>
/// Play-event retention (risk-areas P4.3, decision F1, Legal). While <c>Retention:PlayEventDays</c> is unset nothing is
/// deleted (the job logs "retention not configured" and the health check reports a warning). Aggregates are kept.
/// </summary>
public class PlayRetentionPurger(IAppDbContext db, IOptions<RetentionOptions> options, TimeProvider clock)
{
    private const int BatchSize = 5000;

    /// <summary>Rows deleted, or null when retention is not configured.</summary>
    public async Task<int?> PurgeAsync(CancellationToken ct)
    {
        int? days = options.Value.PlayEventDays;
        if (days is null or <= 0) return null;
        DateTime cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-days.Value);

        int deleted = 0;
        while (true)
        {
            List<PlayEvent> batch = await db.PlayEvents.Where(e => e.ReceivedAt < cutoff && e.ProcessedAt != null)
                .OrderBy(e => e.ReceivedAt).Take(BatchSize).ToListAsync(ct);
            if (batch.Count == 0) return deleted;
            db.PlayEvents.RemoveRange(batch);
            await db.SaveChangesAsync(ct);
            deleted += batch.Count;
        }
    }
}
