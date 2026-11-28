namespace SynthCrate.Domain.Moderation;

/// <summary>What a moderation decision does to its target (P5).</summary>
public enum ModerationAction
{
    Dismiss,
    Hide,
    TakeDown,
    Warn,
    Suspend,
}
