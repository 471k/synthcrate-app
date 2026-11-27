using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Uploads;

/// <summary>
/// The free plan's upload limits, keyed by creator (risk-areas P3.3). Values are placeholders in config (decision
/// F5); trust tiers multiply them and an admin override replaces one for one creator.
/// </summary>
public enum CreatorQuota
{
    /// <summary>Uploads started per creator in a rolling 24 hours.</summary>
    UploadsPerDay,

    /// <summary>Non-deleted tracks per creator.</summary>
    TracksTotal,

    /// <summary>Sum of the creator's stored original sizes, in bytes.</summary>
    StorageBytesTotal,

    /// <summary>Tracks with an accepted original that are not yet processed or failed.</summary>
    PendingUploads,
}

public static class CreatorQuotaKeys
{
    public const string UploadsPerDay = "uploads_per_day";
    public const string TracksTotal = "tracks_total";
    public const string StorageBytesTotal = "storage_bytes_total";
    public const string PendingUploads = "pending_uploads";

    public static readonly IReadOnlyList<string> All = [UploadsPerDay, TracksTotal, StorageBytesTotal, PendingUploads];

    public static string For(CreatorQuota quota) => quota switch
    {
        CreatorQuota.UploadsPerDay => UploadsPerDay,
        CreatorQuota.TracksTotal => TracksTotal,
        CreatorQuota.StorageBytesTotal => StorageBytesTotal,
        CreatorQuota.PendingUploads => PendingUploads,
        _ => throw new ArgumentOutOfRangeException(nameof(quota)),
    };

    public static CreatorQuota? Parse(string key) => key switch
    {
        UploadsPerDay => CreatorQuota.UploadsPerDay,
        TracksTotal => CreatorQuota.TracksTotal,
        StorageBytesTotal => CreatorQuota.StorageBytesTotal,
        PendingUploads => CreatorQuota.PendingUploads,
        _ => null,
    };
}

/// <summary>One limit as it applies to a creator now: what is used, the effective limit and whether it is overridden.</summary>
public record CreatorQuotaUsage(string Key, long Used, long Limit, bool Overridden);

/// <summary>
/// Every upload limit for one creator. <see cref="UploadsPerDayResetsAt"/> is when the oldest upload in the rolling
/// window leaves it (null when none counts).
/// </summary>
public record CreatorQuotaSnapshot(UploadTrustTier Tier, IReadOnlyList<CreatorQuotaUsage> Items, DateTime? UploadsPerDayResetsAt);

/// <summary>The quota arithmetic (P3.3), kept pure so it is unit-tested on its own.</summary>
public static class CreatorLimitMath
{
    /// <summary>An override replaces the value; otherwise the plan value times the tier multiplier, rounded down.</summary>
    public static long Effective(long planValue, decimal tierMultiplier, long? overrideValue) =>
        overrideValue ?? (long)Math.Floor(planValue * tierMultiplier);

    /// <summary>True when adding <paramref name="additional"/> to <paramref name="used"/> would pass the limit.</summary>
    public static bool WouldExceed(long used, long additional, long limit) => used + additional > limit;
}
