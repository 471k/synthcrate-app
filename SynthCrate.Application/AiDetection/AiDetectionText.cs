using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;

namespace SynthCrate.Application.AiDetection;

/// <summary>The public states of a track's detection result (AI detection P3.1).</summary>
public static class AiDetectionStates
{
    public const string Scored = "Scored";
    public const string Inconclusive = "Inconclusive";
    public const string NotScanned = "NotScanned";
    public const string Hidden = "Hidden";
}

/// <summary>
/// The one mapper from a track's latest completed scan to what the public sees (AI detection P3.1), plus the verdict
/// wording and the admin page's backlog arithmetic. Rules, in order: no completed scan → <c>NotScanned</c>; an admin
/// hid the score → <c>Hidden</c> (no numbers); confidence below <c>MinConfidenceToShowPublicly</c> or no involvement
/// figure → <c>Inconclusive</c> (no numbers); otherwise <c>Scored</c>.
/// </summary>
public static class AiDetectionText
{
    public static PublicAiDetectionResponse ToPublic(TrackAiScan? latestCompleted, string? hiddenReason, AiDetectionOptions options)
    {
        if (latestCompleted is null || latestCompleted.Status != AiScanStatus.Completed)
            return new PublicAiDetectionResponse(AiDetectionStates.NotScanned, null, null, null, null, null, false, null, null, null);
        if (hiddenReason is not null)
            return new PublicAiDetectionResponse(AiDetectionStates.Hidden, null, null, null, null, null, false, null, null, null);
        if (latestCompleted.AiInvolvementPercent is null
            || latestCompleted.Confidence is null
            || latestCompleted.Confidence < options.MinConfidenceToShowPublicly)
            return new PublicAiDetectionResponse(AiDetectionStates.Inconclusive, null, null, null, null, null, false, null,
                latestCompleted.CompletedAt, latestCompleted.VendorModelVersion);

        bool partial = latestCompleted.AnalyzedDurationSeconds is decimal analyzed
            && latestCompleted.DurationSeconds is decimal duration && analyzed < duration;
        return new PublicAiDetectionResponse(
            AiDetectionStates.Scored,
            latestCompleted.AiInvolvementPercent,
            Verdict(latestCompleted.Prediction),
            latestCompleted.MostLikelyGenerator,
            Whole(latestCompleted.VocalsAiProbability),
            Whole(latestCompleted.InstrumentalAiProbability),
            partial,
            partial ? Whole(latestCompleted.AnalyzedDurationSeconds) : null,
            latestCompleted.CompletedAt,
            latestCompleted.VendorModelVersion);
    }

    public static string? Verdict(AiScanPrediction? prediction) => prediction switch
    {
        AiScanPrediction.HumanMade => "Human-made",
        AiScanPrediction.PureAi => "Fully AI-generated",
        AiScanPrediction.ProcessedAi => "AI-generated, processed",
        _ => null,
    };

    /// <summary>
    /// Whether a full rescan of <paramref name="tracksInScope"/> every <paramref name="intervalDays"/> days, plus the
    /// recent upload rate, fits the daily and the monthly limit; and how many days a full rescan takes at the daily
    /// limit once uploads are served (null when uploads alone use the whole limit).
    /// </summary>
    public static (bool Fits, int? FullRescanDays) Backlog(int tracksInScope, int intervalDays, double dailyUploads, int perDay, int perMonth)
    {
        int interval = Math.Max(1, intervalDays);
        double dailyNeed = (double)tracksInScope / interval + dailyUploads;
        double monthlyNeed = tracksInScope * (30.0 / interval) + dailyUploads * 30;
        bool fits = dailyNeed <= perDay && monthlyNeed <= perMonth;
        double spare = perDay - dailyUploads;
        int? days = spare <= 0 ? null : (int)Math.Ceiling(tracksInScope / spare);
        return (fits, days);
    }

    private static int? Whole(decimal? value) =>
        value is null ? null : (int)Math.Round(value.Value, 0, MidpointRounding.AwayFromZero);
}
