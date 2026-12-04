using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;

namespace SynthCrate.Application.AiDetection;

/// <summary>The public states of a track's detection result (AI detection P3.1; UnderReview and Reviewed: PD67).</summary>
public static class AiDetectionStates
{
    public const string Scored = "Scored";
    public const string Inconclusive = "Inconclusive";
    public const string NotScanned = "NotScanned";
    public const string Hidden = "Hidden";
    public const string UnderReview = "UnderReview";
    public const string Reviewed = "Reviewed";
}

/// <summary>Where a track's "detector scored it human-made" flags stand (PD67): none, one open, or only resolved ones.</summary>
public enum HumanScanReview
{
    None,
    Open,
    Resolved,
}

/// <summary>
/// The one mapper from a track's latest completed scan to its public detection block (AI detection P3.1), plus the
/// verdict wording and the admin page's backlog arithmetic. <see cref="ToPublic"/> rules, in order: no completed scan →
/// <c>NotScanned</c>; an admin hid the score → <c>Hidden</c> (no numbers); confidence below
/// <c>MinConfidenceToShowPublicly</c> or no involvement figure → <c>Inconclusive</c> (no numbers); otherwise
/// <c>Scored</c>. The creator's view uses <see cref="ToPublic"/> as is (full figures); listeners get
/// <see cref="ForListener"/>, which adds PD67's human-made rules.
/// </summary>
public static class AiDetectionText
{
    /// <summary>
    /// What a listener sees (PD67): "human-made" is a moderation state, never a public label (PD38). After
    /// <see cref="ToPublic"/>'s <c>NotScanned</c> and <c>Hidden</c>: an open <c>AiScanScoresHuman</c> flag →
    /// <c>UnderReview</c>; no open flag, a resolved one, and a latest scan predicting HumanMade → <c>Reviewed</c>; both
    /// with no numbers and no verdict. Otherwise as <see cref="ToPublic"/>, except that a HumanMade verdict is null.
    /// </summary>
    public static PublicAiDetectionResponse ForListener(TrackAiScan? latestCompleted, string? hiddenReason, HumanScanReview review, AiDetectionOptions options)
    {
        PublicAiDetectionResponse shown = ToPublic(latestCompleted, hiddenReason, options);
        if (latestCompleted is null || shown.State is AiDetectionStates.NotScanned or AiDetectionStates.Hidden)
            return shown;
        if (review == HumanScanReview.Open)
            return new PublicAiDetectionResponse(AiDetectionStates.UnderReview, null, null, null, null, null, false, null, null, null);
        bool human = latestCompleted.Prediction == AiScanPrediction.HumanMade;
        if (review == HumanScanReview.Resolved && human)
            return new PublicAiDetectionResponse(AiDetectionStates.Reviewed, null, null, null, null, null, false, null, null, null);
        return human ? shown with { Verdict = null } : shown;
    }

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
