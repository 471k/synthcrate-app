namespace SynthCrate.Domain.Entities;

/// <summary>
/// Append-only record of a trust/compliance-sensitive action. No EF Core query filter; only the admin reads it
/// (GetAuditLogHandler). The template also stored the studio an action concerned; that column went with tenancy
/// (P2): the target type and id say what an action concerned.
/// </summary>
public class AuditLogEntry
{
    private AuditLogEntry() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ActorUserId { get; private set; }
    public string ActorRole { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string TargetType { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }

    /// <summary>Whitelisted, PII-scrubbed JSON — never names/emails/phone numbers/free text. See AuditMetadataBuilder.</summary>
    public string Metadata { get; private set; } = "{}";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public static AuditLogEntry Create(
        Guid actorUserId, string actorRole, string action, string targetType,
        Guid targetId, string metadata) =>
        new()
        {
            ActorUserId = actorUserId,
            ActorRole = actorRole,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Metadata = metadata,
        };
}
