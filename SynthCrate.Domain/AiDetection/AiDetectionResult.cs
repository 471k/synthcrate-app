namespace SynthCrate.Domain.AiDetection;

/// <summary>Why a scan was requested (AI detection P1.1). The trigger sets the scan's priority.</summary>
public enum AiScanTrigger
{
    Upload,
    Rescan,
    AdminRequest,
    CreatorReviewRequest,
}

/// <summary>
/// A scan's lifecycle: <c>Pending</c> → <c>Running</c> → <c>Completed</c> | <c>Failed</c> | <c>Skipped</c>, and
/// <c>Running</c> → <c>Pending</c> for a retryable failure while attempts remain.
/// </summary>
public enum AiScanStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Skipped,
}

/// <summary>The detector's verdict, vendor-neutral.</summary>
public enum AiScanPrediction
{
    HumanMade,
    PureAi,
    ProcessedAi,
}

/// <summary>One analysed window of a track (10 seconds for SH Labs): its start and its AI and pure-AI scores, 0–100.</summary>
public sealed record AiDetectionWindow(decimal StartSeconds, decimal Ai, decimal Pure);

/// <summary>
/// A detector's answer, vendor-neutral (AI detection P1.7). Every field the scan stores except the ids, the analysed
/// windows, and the raw response (with any waveform already removed by the adapter). <c>RemainingDaily</c> and
/// <c>RemainingMonthly</c> are the vendor's own usage figures, when it reports them.
/// </summary>
public sealed record AiDetectionResult(
    string? ModelVersion,
    string? AudioSource,
    decimal? DurationSeconds,
    decimal? AnalyzedDurationSeconds,
    decimal? ProbabilityAi,
    decimal? Confidence,
    AiScanPrediction? Prediction,
    string? MostLikelyGenerator,
    decimal? VocalsAiProbability,
    decimal? InstrumentalAiProbability,
    IReadOnlyList<AiDetectionWindow> Windows,
    string RawJson,
    int? RemainingDaily = null,
    int? RemainingMonthly = null);

/// <summary>What a detector call came to: a result, a failure not worth retrying, or one worth retrying later.</summary>
public abstract record AiDetectionOutcome
{
    private AiDetectionOutcome() { }

    public sealed record Success(AiDetectionResult Result) : AiDetectionOutcome;

    /// <summary>A system failure code (<see cref="AiScanFailureCodes"/>) that retrying cannot fix.</summary>
    public sealed record PermanentFailure(string Code) : AiDetectionOutcome;

    /// <summary>A failure worth retrying, after <paramref name="RetryAfter"/> when the vendor named a wait.</summary>
    public sealed record RetryableFailure(string Code, TimeSpan? RetryAfter) : AiDetectionOutcome;
}

/// <summary>The system failure codes a scan stores. Never vendor text, never personal data.</summary>
public static class AiScanFailureCodes
{
    public const string TooShort = "too_short";
    public const string UnusableAudio = "unusable_audio";
    public const string Unauthorized = "unauthorized";
    public const string RateLimited = "rate_limited";
    public const string VendorError = "vendor_error";
    public const string Timeout = "timeout";
    public const string OriginalMissing = "original_missing";
    public const string NotConfigured = "not_configured";
}
