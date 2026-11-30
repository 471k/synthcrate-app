using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.AiDetection;

/// <summary>
/// One AI-detection scan request for a track (AI detection P1.1). Append-only history: a rescan adds a row, it never
/// edits an old one, so every score a page ever showed can be explained. State changes only through the methods
/// below; an invalid transition throws <see cref="BusinessRuleViolationException"/>. "One open scan per track" is
/// enforced by the requester (MySQL has no partial unique index).
/// </summary>
public class TrackAiScan
{
    /// <summary>The stored response is capped at 64 KiB; a longer one is cut and ends with this marker.</summary>
    public const int MaxVendorResponseLength = 64 * 1024;
    public const string TruncatedMarker = "…truncated";

    private TrackAiScan() { }

    public TrackAiScan(Guid trackId, AiScanTrigger trigger, string vendor, DateTime requestedAt)
    {
        TrackId = trackId;
        Trigger = trigger;
        Priority = PriorityFor(trigger);
        Vendor = vendor;
        RequestedAt = requestedAt;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid TrackId { get; private set; }
    public AiScanTrigger Trigger { get; private set; }
    public AiScanStatus Status { get; private set; } = AiScanStatus.Pending;

    /// <summary>Lower runs first: uploads and admin requests 0, creator review requests 1, rescans 2.</summary>
    public int Priority { get; private set; }

    public int Attempts { get; private set; }
    public DateTime RequestedAt { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }

    public string Vendor { get; private set; } = string.Empty;
    public string? VendorModelVersion { get; private set; }
    public string? AudioSource { get; private set; }
    public decimal? DurationSeconds { get; private set; }
    public decimal? AnalyzedDurationSeconds { get; private set; }
    public decimal? ProbabilityAi { get; private set; }
    public decimal? Confidence { get; private set; }
    public AiScanPrediction? Prediction { get; private set; }
    public string? MostLikelyGenerator { get; private set; }
    public decimal? VocalsAiProbability { get; private set; }
    public decimal? InstrumentalAiProbability { get; private set; }
    public int? WindowCount { get; private set; }
    public int? AiWindowCount { get; private set; }

    /// <summary>AD5: the share of analysed windows scoring at least the threshold, as a whole percent. Null with no windows.</summary>
    public int? AiInvolvementPercent { get; private set; }

    public decimal? MeanWindowAiScore { get; private set; }

    /// <summary>The window threshold in force when this scan was computed, so its history stays explainable.</summary>
    public int? ChunkThresholdUsed { get; private set; }

    /// <summary>A system code from <see cref="AiScanFailureCodes"/>; never vendor text.</summary>
    public string? FailureCode { get; private set; }

    /// <summary>The vendor response without any waveform, capped at 64 KiB. No personal data.</summary>
    public string? VendorResponseJson { get; private set; }

    public bool IsOpen => Status is AiScanStatus.Pending or AiScanStatus.Running;

    public static int PriorityFor(AiScanTrigger trigger) => trigger switch
    {
        AiScanTrigger.Upload => 0,
        AiScanTrigger.AdminRequest => 0,
        AiScanTrigger.CreatorReviewRequest => 1,
        _ => 2,
    };

    public void Start(DateTime now)
    {
        Require(AiScanStatus.Pending, "start");
        Status = AiScanStatus.Running;
        Attempts++;
        StartedAt = now;
        NextAttemptAt = null;
    }

    /// <summary>Stores the result and computes AD5 from the windows at <paramref name="chunkThreshold"/>.</summary>
    public void Complete(AiDetectionResult result, int chunkThreshold, DateTime now)
    {
        Require(AiScanStatus.Running, "complete");
        VendorModelVersion = Cap(result.ModelVersion, 64);
        AudioSource = Cap(result.AudioSource, 16);
        DurationSeconds = result.DurationSeconds;
        AnalyzedDurationSeconds = result.AnalyzedDurationSeconds;
        ProbabilityAi = result.ProbabilityAi;
        Confidence = result.Confidence;
        Prediction = result.Prediction;
        MostLikelyGenerator = Cap(result.MostLikelyGenerator, 64);
        VocalsAiProbability = result.VocalsAiProbability;
        InstrumentalAiProbability = result.InstrumentalAiProbability;

        int windows = result.Windows.Count;
        int aiWindows = result.Windows.Count(w => w.Ai >= chunkThreshold);
        WindowCount = windows;
        AiWindowCount = aiWindows;
        AiInvolvementPercent = InvolvementPercent(aiWindows, windows);
        MeanWindowAiScore = windows == 0 ? null : Math.Round(result.Windows.Average(w => w.Ai), 2, MidpointRounding.AwayFromZero);
        ChunkThresholdUsed = chunkThreshold;

        VendorResponseJson = TruncateResponse(result.RawJson);
        FailureCode = null;
        Status = AiScanStatus.Completed;
        CompletedAt = now;
    }

    /// <summary>Back to <c>Pending</c> for another try at <paramref name="nextAttemptAt"/>, or <c>Failed</c> once attempts are used up.</summary>
    public void FailRetryable(string code, DateTime nextAttemptAt, int maxAttempts, DateTime now)
    {
        Require(AiScanStatus.Running, "retry");
        FailureCode = code;
        if (Attempts >= maxAttempts)
        {
            Status = AiScanStatus.Failed;
            CompletedAt = now;
            NextAttemptAt = null;
            return;
        }
        Status = AiScanStatus.Pending;
        NextAttemptAt = nextAttemptAt;
    }

    public void FailPermanent(string code, DateTime now)
    {
        Require(AiScanStatus.Running, "fail");
        FailureCode = code;
        Status = AiScanStatus.Failed;
        CompletedAt = now;
        NextAttemptAt = null;
    }

    /// <summary>Nothing to scan (e.g. the original is gone). Allowed from <c>Pending</c> or <c>Running</c>.</summary>
    public void Skip(string code, DateTime now)
    {
        if (!IsOpen) throw new BusinessRuleViolationException($"A {Status.ToString().ToLowerInvariant()} scan cannot be skipped.");
        FailureCode = code;
        Status = AiScanStatus.Skipped;
        CompletedAt = now;
        NextAttemptAt = null;
    }

    /// <summary>
    /// A scan left <c>Running</c> (the process died mid-call) goes back to <c>Pending</c>. The interrupted call already
    /// counted as an attempt; once attempts are used up it fails with <c>timeout</c>.
    /// </summary>
    public void RecoverStuck(int maxAttempts, DateTime now) =>
        FailRetryable(AiScanFailureCodes.Timeout, now, maxAttempts, now);

    /// <summary>AD5 rounding: whole percent, halves away from zero; null when nothing was analysed.</summary>
    public static int? InvolvementPercent(int aiWindows, int windows) =>
        windows <= 0 ? null : (int)Math.Round(100m * aiWindows / windows, 0, MidpointRounding.AwayFromZero);

    /// <summary>Caps the stored response at 64 KiB, ending a cut one with <see cref="TruncatedMarker"/>.</summary>
    public static string? TruncateResponse(string? json)
    {
        if (json is null || json.Length <= MaxVendorResponseLength) return json;
        return string.Concat(json.AsSpan(0, MaxVendorResponseLength - TruncatedMarker.Length), TruncatedMarker);
    }

    private static string? Cap(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    private void Require(AiScanStatus expected, string action)
    {
        if (Status != expected)
            throw new BusinessRuleViolationException($"A {Status.ToString().ToLowerInvariant()} scan cannot {action}.");
    }
}
