namespace SynthCrate.Contracts.Responses;

/// <summary>
/// A track's AI detection result as everyone sees it (AI detection P3.1, AD2). <c>State</c> is "Scored",
/// "Inconclusive", "NotScanned", "Hidden", "UnderReview" or "Reviewed" (the last two: PD67, listeners only); the
/// numbers are present only when "Scored". Listeners never get the verdict "Human-made" (PD67). Always the latest
/// <b>completed</b> scan, so a pending rescan never blanks the current result.
/// </summary>
public record PublicAiDetectionResponse(
    string State,
    int? AiInvolvementPercent,
    string? Verdict,
    string? LikelyGenerator,
    int? VocalsAiPercent,
    int? InstrumentalAiPercent,
    bool PartialAnalysis,
    int? AnalyzedSeconds,
    DateTime? ScannedAt,
    string? DetectorVersion);

/// <summary>
/// The creator's view of their track's detection (AI detection P3.1): the public block with the full figures (even when
/// hidden or under review), the raw figures, and <c>ListenerState</c>, the state listeners get on the track page (PD70:
/// "Scored", "Inconclusive", "NotScanned", "Hidden", "UnderReview" or "Reviewed").
/// </summary>
public record CreatorAiDetectionResponse(
    PublicAiDetectionResponse Public,
    bool HiddenByAdmin,
    string? LatestStatus,
    string? LatestFailureCode,
    decimal? ProbabilityAi,
    decimal? Confidence,
    string? DeclaredGenerator,
    string? DeclaredVocals,
    bool ReviewRequestOpen,
    bool HasCompletedScan,
    DateTime? NextRescanDue,
    string ListenerState);

/// <summary>One scan row for the admin page (every column except the raw response).</summary>
public record AdminAiScanResponse(
    Guid Id,
    Guid TrackId,
    string TrackTitle,
    string TrackSlug,
    string CreatorName,
    string Trigger,
    string Status,
    int Priority,
    int Attempts,
    DateTime RequestedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    DateTime? NextAttemptAt,
    string Vendor,
    string? VendorModelVersion,
    string? AudioSource,
    decimal? DurationSeconds,
    decimal? AnalyzedDurationSeconds,
    decimal? ProbabilityAi,
    decimal? Confidence,
    string? Prediction,
    string? MostLikelyGenerator,
    decimal? VocalsAiProbability,
    decimal? InstrumentalAiProbability,
    int? WindowCount,
    int? AiWindowCount,
    int? AiInvolvementPercent,
    decimal? MeanWindowAiScore,
    int? ChunkThresholdUsed,
    string? FailureCode,
    bool ScoreHidden,
    string? ScoreHiddenReason);

/// <summary>One scan with its stored vendor response, for the admin drawer.</summary>
public record AdminAiScanDetailResponse(AdminAiScanResponse Scan, string? VendorResponseJson);

public record AdminAiScanPageResponse(List<AdminAiScanResponse> Items, int TotalCount, int Page, int PageSize);

/// <summary>The admin status card (AI detection P3.1): switches, quota against limits, backlog and whether it fits.</summary>
public record AiDetectionStatusResponse(
    bool Enabled,
    bool Configured,
    bool VendorTermsReviewed,
    string Vendor,
    int UsedToday,
    int LimitPerDay,
    int UsedThisMonth,
    int LimitPerMonth,
    int? VendorRemainingDaily,
    int? VendorRemainingMonthly,
    DateTime? PausedUntil,
    int Pending,
    int FailedLast7Days,
    int TracksInScope,
    int RescanIntervalDays,
    bool BacklogFitsInterval,
    int? FullRescanDays);
