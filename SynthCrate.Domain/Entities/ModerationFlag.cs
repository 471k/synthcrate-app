using SynthCrate.Domain.Moderation;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A signal the system raises for the admin moderation queue: duplicate audio, a protected-name match, a repeat
/// offender, reporter abuse. Created in P1 because P3's duplicate-file rule writes it before P5 builds the queue. A
/// flag never acts on its own.
/// </summary>
public class ModerationFlag
{
    private ModerationFlag() { }

    public ModerationFlag(ModerationFlagType type, ModerationTargetType targetType, Guid targetId, string detail, DateTime createdAt)
    {
        Type = type;
        TargetType = targetType;
        TargetId = targetId;
        Detail = detail;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public ModerationFlagType Type { get; private set; }
    public ModerationTargetType TargetType { get; private set; }
    public Guid TargetId { get; private set; }

    /// <summary>Ids and the system's own wording only, never personal data.</summary>
    public string Detail { get; private set; } = string.Empty;

    public ModerationFlagStatus Status { get; private set; } = ModerationFlagStatus.Open;
    public DateTime CreatedAt { get; private set; }

    public void Resolve() => Status = ModerationFlagStatus.Resolved;
}
