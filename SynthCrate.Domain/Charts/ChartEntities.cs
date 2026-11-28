namespace SynthCrate.Domain.Charts;

/// <summary>The chart families (risk-areas P4.6), after Beatport's structure.</summary>
public enum ChartType
{
    OverallTop100,
    GenreTop100,
    Hype,
    StaffPicks,
}

public enum ChartPeriodType
{
    Weekly,
}

/// <summary>
/// One computed chart for one period (risk-areas P4.6). Recomputing a period writes version n+1 and moves
/// <see cref="IsCurrent"/>; old versions stay, so a chart can be explained after the fact. Never computed at request
/// time.
/// </summary>
public class ChartSnapshot
{
    private ChartSnapshot() { }

    public ChartSnapshot(ChartType chartType, Guid? genreId, ChartPeriodType periodType, DateOnly periodStart, DateOnly periodEnd,
        int version, DateTime computedAt)
    {
        ChartType = chartType;
        GenreId = genreId;
        PeriodType = periodType;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
        Version = version;
        ComputedAt = computedAt;
        IsCurrent = true;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public ChartType ChartType { get; private set; }
    public Guid? GenreId { get; private set; }
    public ChartPeriodType PeriodType { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public int Version { get; private set; }
    public bool IsCurrent { get; private set; }
    public DateTime ComputedAt { get; private set; }

    public List<ChartSnapshotEntry> Entries { get; private set; } = [];

    public void Supersede() => IsCurrent = false;
}

/// <summary>One ranked track in a snapshot.</summary>
public class ChartSnapshotEntry
{
    private ChartSnapshotEntry() { }

    public ChartSnapshotEntry(Guid snapshotId, int rank, Guid trackId, decimal score, int chartEligiblePlays, int? previousRank)
    {
        SnapshotId = snapshotId;
        Rank = rank;
        TrackId = trackId;
        Score = score;
        ChartEligiblePlays = chartEligiblePlays;
        PreviousRank = previousRank;
    }

    public Guid SnapshotId { get; private set; }
    public int Rank { get; private set; }
    public Guid TrackId { get; private set; }
    public decimal Score { get; private set; }
    public int ChartEligiblePlays { get; private set; }
    public int? PreviousRank { get; private set; }
}

/// <summary>An admin-curated staff pick (risk-areas P4.6): the StaffPicks chart is these, never computed.</summary>
public class StaffPick
{
    private StaffPick() { }

    public StaffPick(Guid trackId, Guid addedByUserId, int sortOrder, DateTime addedAt)
    {
        TrackId = trackId;
        AddedByUserId = addedByUserId;
        SortOrder = sortOrder;
        AddedAt = addedAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TrackId { get; private set; }
    public Guid AddedByUserId { get; private set; }
    public int SortOrder { get; private set; }
    public DateTime AddedAt { get; private set; }
}
