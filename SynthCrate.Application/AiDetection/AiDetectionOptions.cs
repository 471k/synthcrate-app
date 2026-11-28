namespace SynthCrate.Application.AiDetection;

/// <summary>
/// AI music detection (configuration section <c>AiDetection</c>; AI detection prompt 2026-11-28). On by default (AD3).
/// The thresholds are engineering placeholders (O4) and the limits default to SH Labs' free Verified plan (O1). The
/// API key comes only from the environment (<c>AiDetection__ShLabs__ApiKey</c>) or Vault; <c>appsettings.json</c>
/// carries an empty value.
/// </summary>
public class AiDetectionOptions
{
    public const string SectionName = "AiDetection";

    /// <summary>AD3: scans are requested and dispatched when true.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>AD7: whether Legal has reviewed the vendor's data terms. Shown on the admin page; blocks nothing.</summary>
    public bool VendorTermsReviewed { get; set; }

    /// <summary>AD4: the catalog is rescanned this often. 1–365; Phi named 15 or 30.</summary>
    public int RescanIntervalDays { get; set; } = 30;

    /// <summary>O4 placeholder: a 10-second window counts as AI at this score or above (AD5).</summary>
    public int ChunkAiThreshold { get; set; } = 50;

    /// <summary>O4 placeholder: below this detector confidence the public page says "Inconclusive".</summary>
    public int MinConfidenceToShowPublicly { get; set; } = 60;

    /// <summary>O4 placeholder: a human-made verdict at this confidence or above raises <c>AiScanScoresHuman</c>.</summary>
    public int HumanScoreFlagConfidence { get; set; } = 80;

    /// <summary>O4 placeholder: the vocals-AI score that contradicts a vocals declaration.</summary>
    public int VocalsMismatchThreshold { get; set; } = 85;

    /// <summary>Calls per scan before a retryable failure becomes final.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Lifetime of the presigned read URL handed to the vendor.</summary>
    public int PresignedUrlTtlMinutes { get; set; } = 15;

    public AiDetectionLimits Limits { get; set; } = new();

    public ShLabsOptions ShLabs { get; set; } = new();
}

/// <summary>O1: the vendor plan's request limits. Defaults are SH Labs Verified (free): 10/min, 500/day, 10,000/month.</summary>
public class AiDetectionLimits
{
    public int PerMinute { get; set; } = 10;
    public int PerDay { get; set; } = 500;
    public int PerMonth { get; set; } = 10_000;
}

/// <summary>SH Labs connection settings. <see cref="ApiKey"/> is never set in a file.</summary>
public class ShLabsOptions
{
    public string BaseUrl { get; set; } = "https://shlabs.music";
    public int TimeoutSeconds { get; set; } = 60;
    public string ApiKey { get; set; } = string.Empty;
}
