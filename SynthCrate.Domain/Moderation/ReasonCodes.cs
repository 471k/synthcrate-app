namespace SynthCrate.Domain.Moderation;

/// <summary>
/// The ground a moderation decision cites in its statement of reasons (P5, <c>ModerationDecision.GroundCode</c>).
/// One vocabulary for reports, decisions and appeals, created in P1 so every phase references one place. The wording
/// shown to users for each ground is Legal's (F2); these are identifiers only.
/// </summary>
public enum ModerationGroundCode
{
    Impersonation,
    RightsInfringement,
    HatefulContent,
    Spam,
    MissingOrFalseAiDisclosure,
    Other,
}
