namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Marks a MediatR command whose successful execution must be recorded in the
/// structured audit log. Picked up by AuditLogBehavior in the Application layer's
/// MediatR pipeline (registered after PlanLimitBehavior in Program.cs), which logs
/// ONLY after the handler (and its SaveChangesAsync) completes without throwing —
/// mirrors PlanLimitBehavior's own "IQuotaCheckedCommand" precedent.
/// See docs/claude/architecture.md Decisions Log — "Structured Admin/Audit Log".
/// </summary>
public interface IAuditableCommand
{
    string AuditAction { get; }
    string AuditTargetType { get; }
    Guid AuditTargetId { get; }
}
