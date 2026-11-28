namespace SynthCrate.Domain.Plays;

/// <summary>Where a play came from (risk-areas P4.3).</summary>
public enum PlaySource
{
    Web,
    Embed,
    Api,
}

/// <summary>The user-agent class stored instead of the raw user agent (risk-areas P4.2).</summary>
public enum UaClass
{
    Browser,
    KnownBot,
    Headless,
    Unknown,
}

/// <summary>
/// One completed play (risk-areas P4.3), written by <c>POST /api/v1/plays/complete</c> and judged later by the fraud
/// sweep. No identifier is stored in clear: the IP is truncated (/24, /48) then HMAC'd with a versioned pepper, the
/// device id is an HMAC of that and the user-agent class, and the user agent itself is only its class.
/// <see cref="ExclusionReason"/> is set at ingestion (below threshold, implausible timing, token replay) or by the
/// sweep; null after processing means the play counts toward charts.
/// </summary>
public class PlayEvent
{
    private PlayEvent() { }

    public PlayEvent(
        Guid trackId, Guid? listenerUserId, string deviceHash, string ipPrefixHash, int pepperVersion, UaClass uaClass,
        PlaySource source, int listenedMs, int? trackDurationMsAtPlay, DateTime issuedAt, DateTime receivedAt,
        Guid clientEventId, PlayExclusionReason? exclusionReason)
    {
        TrackId = trackId;
        ListenerUserId = listenerUserId;
        DeviceHash = deviceHash;
        IpPrefixHash = ipPrefixHash;
        PepperVersion = pepperVersion;
        UaClass = uaClass;
        Source = source;
        IsAuthenticated = listenerUserId is not null;
        ListenedMs = listenedMs;
        TrackDurationMsAtPlay = trackDurationMsAtPlay;
        IssuedAt = issuedAt;
        ReceivedAt = receivedAt;
        ClientEventId = clientEventId;
        ExclusionReason = exclusionReason;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TrackId { get; private set; }
    public Guid? ListenerUserId { get; private set; }
    public string DeviceHash { get; private set; } = string.Empty;
    public string IpPrefixHash { get; private set; } = string.Empty;
    public int PepperVersion { get; private set; }
    public UaClass UaClass { get; private set; }
    public PlaySource Source { get; private set; }
    public bool IsAuthenticated { get; private set; }
    public int ListenedMs { get; private set; }
    public int? TrackDurationMsAtPlay { get; private set; }
    public DateTime IssuedAt { get; private set; }
    public DateTime ReceivedAt { get; private set; }
    public Guid ClientEventId { get; private set; }
    public PlayExclusionReason? ExclusionReason { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    /// <summary>The sweep's verdict: an exclusion (or none) and the processing time. Never re-judges a row.</summary>
    public void Process(PlayExclusionReason? reason, DateTime now)
    {
        if (ProcessedAt is not null) return;
        ExclusionReason ??= reason;
        ProcessedAt = now;
    }

    /// <summary>Plays that count toward a track's play count: not excluded, or excluded only from charts.</summary>
    public static bool CountsAsQualified(PlayExclusionReason? reason) =>
        reason is null or PlayExclusionReason.AnonymousNotCounted or PlayExclusionReason.EmbedNotCounted;
}

/// <summary>Daily play counts per track (risk-areas P4.5). No identifiers.</summary>
public class TrackPlayDailyAggregate
{
    private TrackPlayDailyAggregate() { }

    public TrackPlayDailyAggregate(Guid trackId, DateOnly date, int qualifiedPlays, int chartEligiblePlays, int distinctChartEligibleListeners)
    {
        TrackId = trackId;
        Date = date;
        QualifiedPlays = qualifiedPlays;
        ChartEligiblePlays = chartEligiblePlays;
        DistinctChartEligibleListeners = distinctChartEligibleListeners;
    }

    public Guid TrackId { get; private set; }
    public DateOnly Date { get; private set; }
    public int QualifiedPlays { get; private set; }
    public int ChartEligiblePlays { get; private set; }
    public int DistinctChartEligibleListeners { get; private set; }
}

/// <summary>Daily exclusion counts per track and reason (risk-areas P4.5), for disputes. No identifiers.</summary>
public class PlayExclusionDailyAggregate
{
    private PlayExclusionDailyAggregate() { }

    public PlayExclusionDailyAggregate(Guid trackId, DateOnly date, PlayExclusionReason reason, int count)
    {
        TrackId = trackId;
        Date = date;
        Reason = reason;
        Count = count;
    }

    public Guid TrackId { get; private set; }
    public DateOnly Date { get; private set; }
    public PlayExclusionReason Reason { get; private set; }
    public int Count { get; private set; }
}
