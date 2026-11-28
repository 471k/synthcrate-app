namespace SynthCrate.Domain.Moderation;

/// <summary>Signals the system raises for the admin queue (P5). A flag never acts on its own.</summary>
public enum ModerationFlagType
{
    DuplicateAudio,
    ProtectedNameMatch,
    RepeatOffenderThreshold,
    ReporterAbuse,
}

public enum ModerationFlagStatus
{
    Open,
    Resolved,
}
