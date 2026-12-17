namespace SynthCrate.Contracts.Responses;

/// <summary>The rate card in use (risk-areas P7.1): configuration values, never hard-coded, with where they came from.</summary>
public record AudioCostRateCardResponse(
    decimal StorageUsdPerGbMonth,
    decimal InfrequentAccessUsdPerGbMonth,
    decimal InfrequentAccessRetrievalUsdPerGb,
    decimal ClassAUsdPerMillion,
    decimal ClassBUsdPerMillion,
    decimal EgressUsdPerGb,
    decimal FreeStorageGbMonth,
    long FreeClassA,
    long FreeClassB,
    string RatesVerifiedOn,
    string RatesSource);

/// <summary>One line of an estimate: the quantity, the billable quantity after the free tier, and its cost.</summary>
public record AudioCostLineResponse(string Item, decimal Quantity, string Unit, decimal BillableQuantity, decimal CostUsd, string Formula);

/// <summary>
/// A monthly cost estimate for one scenario (risk-areas P7.2). <c>Inputs</c> echoes every input used; transcoding
/// minutes are an assumption (the real-time factor is not measured yet).
/// </summary>
public record AudioCostEstimateResponse(
    Dictionary<string, decimal> Inputs,
    List<AudioCostLineResponse> Lines,
    decimal TotalUsd,
    decimal TranscodingMinutes,
    string TranscodingNote,
    AudioCostRateCardResponse Rates);

/// <summary>Admin: stored audio bytes from real rows, and the bytes served this month (an estimate).</summary>
public record AudioCostMeteringResponse(
    long TotalStoredBytes,
    long OriginalBytes,
    long RenditionBytes,
    long PreviewBytes,
    int TracksWithAudio,
    List<CreatorStorageResponse> TopCreators,
    long QualifiedPlaysThisMonth,
    long EstimatedBytesServedThisMonth,
    string ServedNote,
    int TracksWithPreview = 0,
    long AveragePreviewBytes = 0,
    long AverageFullTrackBytes = 0);

public record CreatorStorageResponse(Guid ArtistId, string CreatorName, long StoredBytes, int Tracks);

/// <summary>The budget guardrail's last result (risk-areas P7.4). No budget is set by default (F6).</summary>
public record AudioCostStatusResponse(
    decimal? MonthToDateEstimateUsd,
    decimal? MonthlyBudgetUsd,
    int AlertThresholdPercent,
    bool Alert,
    DateTime? ComputedAt);
