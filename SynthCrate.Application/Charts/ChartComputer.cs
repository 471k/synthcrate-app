using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Plays;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Application.Charts;

/// <summary>
/// Weekly chart computation (risk-areas P4.6), always in a background job, never at request time. A period runs Monday
/// to Sunday (UTC). Inputs: chart-eligible plays (no exclusion code at all) received in the period, on tracks that pass
/// <see cref="ChartEligibility"/> when computed. Score: distinct listeners (accounts, plus devices for anonymous plays
/// once F7 lets them count); ties go to more plays, then the track id so a recompute is deterministic.
/// - <c>OverallTop100</c>: every eligible track.
/// - <c>GenreTop100</c>: one chart per genre with eligible plays.
/// - <c>Hype</c>: tracks by creators on the <c>New</c> upload trust tier, or under <c>Charts:Hype:MaxCreatorPlays</c>
///   all-time chart-eligible plays (placeholder, F8).
/// - <c>StaffPicks</c>: curated (<see cref="StaffPick"/>), never computed.
/// Recomputing a period writes version n+1 and supersedes the current snapshot of the same type and genre; old
/// versions are kept. <c>PreviousRank</c> comes from the latest snapshot of the week before. Chart reads apply the
/// visibility rule again, so a takedown disappears at once; <see cref="RebuildForTrackAsync"/> also recomputes the
/// affected periods so the stored ranks close up.
/// </summary>
public class ChartComputer(IAppDbContext db, IOptions<ChartOptions> options, TimeProvider clock)
{
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The week containing today (UTC).</summary>
    public DateOnly CurrentWeekStart() => WeekStart(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));

    /// <summary>Computes every chart for the week starting <paramref name="periodStart"/>; returns snapshots written.</summary>
    public async Task<int> ComputeAsync(DateOnly periodStart, CancellationToken ct)
    {
        periodStart = WeekStart(periodStart);
        DateOnly periodEnd = periodStart.AddDays(6);
        DateTime from = periodStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime to = from.AddDays(7);
        int size = Math.Max(1, options.Value.Size);

        IQueryable<PlayEvent> plays = db.PlayEvents.AsNoTracking()
            .Where(e => e.ProcessedAt != null && e.ExclusionReason == null && e.ReceivedAt >= from && e.ReceivedAt < to);
        var playCounts = await plays.GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Count() }).ToListAsync(ct);
        var accounts = await plays.Where(e => e.ListenerUserId != null).GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Select(e => e.ListenerUserId).Distinct().Count() }).ToListAsync(ct);
        var devices = await plays.Where(e => e.ListenerUserId == null).GroupBy(e => e.TrackId)
            .Select(g => new { TrackId = g.Key, Count = g.Select(e => e.DeviceHash).Distinct().Count() }).ToListAsync(ct);

        List<Guid> candidateIds = playCounts.Select(p => p.TrackId).ToList();
        var eligible = await db.Tracks.AsNoTracking().WhereChartEligible()
            .Where(t => candidateIds.Contains(t.Id))
            .Select(t => new { t.Id, t.GenreId, t.ArtistId, IsNewCreator = t.Artist.UploadTrustTier == UploadTrustTier.New })
            .ToListAsync(ct);

        Dictionary<Guid, int> accountsBy = accounts.ToDictionary(x => x.TrackId, x => x.Count);
        Dictionary<Guid, int> devicesBy = devices.ToDictionary(x => x.TrackId, x => x.Count);
        Dictionary<Guid, int> playsBy = playCounts.ToDictionary(x => x.TrackId, x => x.Count);
        List<Scored> scored = eligible
            .Select(t => new Scored(t.Id, t.GenreId, t.ArtistId, t.IsNewCreator,
                accountsBy.GetValueOrDefault(t.Id) + devicesBy.GetValueOrDefault(t.Id), playsBy.GetValueOrDefault(t.Id)))
            .ToList();

        List<Guid> artistIds = scored.Select(s => s.ArtistId).Distinct().ToList();
        var artistTotals = await db.TrackPlayDailyAggregates.AsNoTracking()
            .Join(db.Tracks, a => a.TrackId, t => t.Id, (a, t) => new { t.ArtistId, a.ChartEligiblePlays })
            .Where(x => artistIds.Contains(x.ArtistId))
            .GroupBy(x => x.ArtistId)
            .Select(g => new { ArtistId = g.Key, Plays = g.Sum(x => x.ChartEligiblePlays) })
            .ToListAsync(ct);
        Dictionary<Guid, int> artistPlays = artistTotals.ToDictionary(x => x.ArtistId, x => x.Plays);
        int hypeCap = options.Value.Hype.MaxCreatorPlays;

        DateTime now = clock.GetUtcNow().UtcDateTime;
        int written = 0;
        written += await WriteAsync(ChartType.OverallTop100, null, scored, periodStart, periodEnd, size, now, ct);
        foreach (IGrouping<Guid?, Scored> genre in scored.Where(s => s.GenreId != null).GroupBy(s => s.GenreId))
            written += await WriteAsync(ChartType.GenreTop100, genre.Key, genre.ToList(), periodStart, periodEnd, size, now, ct);
        written += await WriteAsync(ChartType.Hype, null,
            scored.Where(s => s.IsNewCreator || artistPlays.GetValueOrDefault(s.ArtistId) < hypeCap).ToList(), periodStart, periodEnd, size, now, ct);

        await db.SaveChangesAsync(ct);
        return written;
    }

    /// <summary>Recomputes every period whose current snapshot ranks the track (a takedown or a hidden track).</summary>
    public async Task<int> RebuildForTrackAsync(Guid trackId, CancellationToken ct)
    {
        List<DateOnly> periods = await db.ChartSnapshots.AsNoTracking()
            .Where(s => s.IsCurrent && s.Entries.Any(e => e.TrackId == trackId))
            .Select(s => s.PeriodStart)
            .Distinct()
            .ToListAsync(ct);
        int written = 0;
        foreach (DateOnly period in periods)
            written += await ComputeAsync(period, ct);
        return written;
    }

    private async Task<int> WriteAsync(ChartType type, Guid? genreId, List<Scored> tracks, DateOnly periodStart, DateOnly periodEnd,
        int size, DateTime now, CancellationToken ct)
    {
        List<ChartSnapshot> current = await db.ChartSnapshots
            .Where(s => s.ChartType == type && s.GenreId == genreId && s.IsCurrent).ToListAsync(ct);
        int? latestVersion = await db.ChartSnapshots
            .Where(s => s.ChartType == type && s.GenreId == genreId && s.PeriodStart == periodStart)
            .Select(s => (int?)s.Version).MaxAsync(ct);
        int version = (latestVersion ?? 0) + 1;

        DateOnly previousPeriod = periodStart.AddDays(-7);
        Guid? previousId = await db.ChartSnapshots.AsNoTracking()
            .Where(s => s.ChartType == type && s.GenreId == genreId && s.PeriodStart == previousPeriod)
            .OrderByDescending(s => s.Version)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);
        Dictionary<Guid, int> previousRanks = previousId is null
            ? []
            : await db.ChartSnapshotEntries.AsNoTracking().Where(e => e.SnapshotId == previousId)
                .ToDictionaryAsync(e => e.TrackId, e => e.Rank, ct);

        foreach (ChartSnapshot snapshot in current) snapshot.Supersede();
        ChartSnapshot next = new(type, genreId, ChartPeriodType.Weekly, periodStart, periodEnd, version, now);
        int rank = 0;
        foreach (Scored s in tracks.OrderByDescending(s => s.Listeners).ThenByDescending(s => s.Plays).ThenBy(s => s.TrackId).Take(size))
        {
            rank++;
            next.Entries.Add(new ChartSnapshotEntry(next.Id, rank, s.TrackId, s.Listeners, s.Plays,
                previousRanks.TryGetValue(s.TrackId, out int previous) ? previous : null));
        }
        db.ChartSnapshots.Add(next);
        return 1;
    }

    private sealed record Scored(Guid TrackId, Guid? GenreId, Guid ArtistId, bool IsNewCreator, int Listeners, int Plays);
}
