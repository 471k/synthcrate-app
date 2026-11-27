namespace SynthCrate.Contracts.Responses;

/// <summary>ActorName is the account's given name, resolved when the page is read (Phi, 19 Nov: current name, never a
/// stored copy), for staff roles only: a listener is never named. ActorAccountDeleted is true when the actor's account
/// no longer exists. The template also carried the studio an entry concerned; that went with tenancy (P2).</summary>
public record AuditLogEntryResponse(
    Guid Id,
    Guid ActorUserId,
    string ActorRole,
    string Action,
    string TargetType,
    Guid TargetId,
    string Metadata,
    DateTime CreatedAt,
    string? ActorName = null,
    bool ActorAccountDeleted = false);

public record AuditLogPageResponse(
    List<AuditLogEntryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);

public record AuditLogVocabularyResponse(
    IReadOnlyList<string> Actions,
    IReadOnlyList<string> TargetTypes);
