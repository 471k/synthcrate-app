using System.Globalization;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.AiDetection;

/// <summary>
/// The moderation flags a completed scan raises (AI detection P2.4). Pure: the caller loads the declaration and the
/// track's open flag types and saves what this returns. At most one flag of each type while an open one exists. A flag
/// never acts on its own (AD6). No generator-mismatch flag (O7). Detail text is ids and system wording only.
/// </summary>
public static class AiScanFlagRules
{
    public static List<ModerationFlag> Evaluate(
        TrackAiScan scan, VocalsMode? declaredVocals, IReadOnlyCollection<ModerationFlagType> openFlagTypes,
        AiDetectionOptions options, DateTime now)
    {
        List<ModerationFlag> flags = [];
        if (scan.Status != AiScanStatus.Completed) return flags;

        if (scan.Prediction == AiScanPrediction.HumanMade
            && scan.Confidence is decimal confidence && confidence >= options.HumanScoreFlagConfidence
            && !openFlagTypes.Contains(ModerationFlagType.AiScanScoresHuman))
        {
            flags.Add(new ModerationFlag(ModerationFlagType.AiScanScoresHuman, ModerationTargetType.Track, scan.TrackId,
                $"Detector scored this track as human-made ({Pct(confidence)}% confidence, scan {scan.Id}). Check for a re-upload of a real recording.",
                now));
        }

        if (scan.VocalsAiProbability is decimal vocals && declaredVocals is VocalsMode declared
            && !openFlagTypes.Contains(ModerationFlagType.AiVocalsDeclarationMismatch))
        {
            int threshold = options.VocalsMismatchThreshold;
            bool mismatch = declared switch
            {
                VocalsMode.HumanVocals => vocals >= threshold,
                VocalsMode.SyntheticVocals => vocals <= 100 - threshold,
                _ => false,
            };
            if (mismatch)
                flags.Add(new ModerationFlag(ModerationFlagType.AiVocalsDeclarationMismatch, ModerationTargetType.Track, scan.TrackId,
                    $"Declared vocals: {declared}. Detector vocals AI score {Pct(vocals)}% (scan {scan.Id}).", now));
        }

        return flags;
    }

    private static string Pct(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>When a retryable failure is tried again (AI detection P2.2): after the vendor's stated wait, else 2^attempts minutes.</summary>
public static class AiDetectionBackoff
{
    public static DateTime NextAttempt(DateTime now, int attempts, TimeSpan? retryAfter) =>
        now + (retryAfter ?? TimeSpan.FromMinutes(Math.Pow(2, Math.Clamp(attempts, 0, 10))));
}
