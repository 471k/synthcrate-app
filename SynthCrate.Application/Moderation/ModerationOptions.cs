using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Moderation;

/// <summary>
/// Moderation rules (configuration section <c>Moderation</c>, risk-areas P5). Every threshold is unset by default
/// (F14): unset means the signal is off. <see cref="AutoSuspend"/> is false and no automatic suspension exists.
/// </summary>
public class ModerationOptions
{
    public const string SectionName = "Moderation";

    /// <summary>How long a creator has to appeal (placeholder, F2).</summary>
    public int AppealWindowDays { get; set; } = 30;

    public StrikeSignalOptions RepeatOffender { get; set; } = new();
    public ReporterAbuseOptions ReporterAbuse { get; set; } = new();

    /// <summary>Documented off switch. No code reads it to suspend anyone: suspension is always an admin decision.</summary>
    public bool AutoSuspend { get; set; }
}

public class StrikeSignalOptions
{
    public int? WindowDays { get; set; }
    public int? ThresholdStrikes { get; set; }
}

public class ReporterAbuseOptions
{
    public int? WindowDays { get; set; }
    public int? ThresholdDismissed { get; set; }
}

/// <summary>Policy wording Legal has not written yet (F2). Shown and stored visibly marked.</summary>
public static class ModerationWording
{
    public const string Placeholder = "[PLACEHOLDER: Legal wording pending]";

    public static string GroundText(ModerationGroundCode ground) => ground switch
    {
        ModerationGroundCode.Impersonation => $"{Placeholder} Impersonation of another artist or person.",
        ModerationGroundCode.RightsInfringement => $"{Placeholder} Infringement of someone else's rights in the work.",
        ModerationGroundCode.HatefulContent => $"{Placeholder} Hateful or abusive content.",
        ModerationGroundCode.Spam => $"{Placeholder} Spam or misleading content.",
        ModerationGroundCode.MissingOrFalseAiDisclosure => $"{Placeholder} Missing or false AI provenance.",
        _ => $"{Placeholder} Breach of the uploader terms.",
    };

    public static string RedressInfo(int appealWindowDays) =>
        $"{Placeholder} You can appeal this decision within {appealWindowDays} days from Moderation notices in your creator menu.";
}
