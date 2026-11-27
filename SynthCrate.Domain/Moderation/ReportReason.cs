namespace SynthCrate.Domain.Moderation;

/// <summary>Why someone reports content (P5). RightsClaim and Impersonation need contact details and good faith.</summary>
public enum ReportReason
{
    Impersonation,
    RightsClaim,
    HatefulContent,
    Spam,
    Other,
}
