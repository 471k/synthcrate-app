using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Uploads;

/// <summary>What happens when a different creator uploads byte-identical audio (risk-areas P3.2).</summary>
public enum DuplicateAcrossCreatorsAction
{
    Allow,
    FlagForReview,
    BlockPublish,
}

/// <summary>
/// Upload limits and rules (configuration section <c>Upload</c>, risk-areas P3). **Every value is a placeholder**
/// (decision F5, Product/Finance): the defaults below exist so the code and tests run, and each is listed in the
/// run report. <see cref="Limits"/> are the free plan's limit keys (instructions §9.5: one free plan).
/// </summary>
public class UploadOptions
{
    public const string SectionName = "Upload";

    /// <summary>Per file. Placeholder 300 MiB.</summary>
    public long MaxBytes { get; set; } = 300L * 1024 * 1024;

    /// <summary>Per file, enforced once audio inspection exists (F12). Placeholder 900 s.</summary>
    public int MaxDurationSeconds { get; set; } = 900;

    /// <summary>Placeholder default <c>FlagForReview</c> (F5/F14).</summary>
    public DuplicateAcrossCreatorsAction DuplicateAcrossCreatorsAction { get; set; } = DuplicateAcrossCreatorsAction.FlagForReview;

    public FreePlanUploadLimits Limits { get; set; } = new();

    public TierMultiplierOptions TierMultipliers { get; set; } = new();

    public decimal MultiplierFor(UploadTrustTier tier) => tier switch
    {
        UploadTrustTier.Standard => TierMultipliers.Standard,
        UploadTrustTier.Trusted => TierMultipliers.Trusted,
        _ => TierMultipliers.New,
    };
}

/// <summary>The free plan's upload limit keys. Placeholders (F5).</summary>
public class FreePlanUploadLimits
{
    public long UploadsPerDay { get; set; } = 5;
    public long TracksTotal { get; set; } = 50;
    public long StorageBytesTotal { get; set; } = 5L * 1024 * 1024 * 1024;
    public long PendingUploads { get; set; } = 3;
}

/// <summary>Trust-tier multipliers. Placeholders (F5, F18).</summary>
public class TierMultiplierOptions
{
    public decimal New { get; set; } = 1m;
    public decimal Standard { get; set; } = 2m;
    public decimal Trusted { get; set; } = 4m;
}
