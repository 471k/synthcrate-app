namespace SynthCrate.Domain.Moderation;

/// <summary>Signals the system raises for the admin queue (P5). A flag never acts on its own.</summary>
public enum ModerationFlagType
{
    DuplicateAudio,
    ProtectedNameMatch,
    RepeatOffenderThreshold,
    ReporterAbuse,

    // AI detection P1.3: raised by a completed scan or a creator's review request; they never act on their own.
    AiScanScoresHuman,
    AiVocalsDeclarationMismatch,
    AiScanReviewRequested,
}

public enum ModerationFlagStatus
{
    Open,
    Resolved,
}
