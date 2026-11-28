namespace SynthCrate.Contracts.Responses;

/// <summary>
/// The statement of reasons frozen into a decision (risk-areas P5.1). Wording marked <c>[PLACEHOLDER ...]</c> is
/// waiting for Legal (F2).
/// </summary>
public record StatementOfReasonsResponse(
    Guid DecisionId,
    DateTime DecidedAt,
    string TargetType,
    Guid TargetId,
    string TargetTitle,
    string Action,
    string GroundCode,
    string GroundText,
    string FactsAndCircumstances,
    bool BasedOnNotice,
    bool AutomatedMeans,
    string TerritorialScope,
    string RedressInfo,
    int AppealWindowDays);

/// <summary>What a report or decision is about, as the admin queue shows it.</summary>
public record ModerationTargetResponse(string Type, Guid Id, string Title, string Status, Guid? CreatorArtistId, string? CreatorName, string? PublicPath);

public record ContentReportSummaryResponse(
    Guid Id,
    string TargetType,
    Guid TargetId,
    string? TargetTitle,
    string Reason,
    string Status,
    string Priority,
    Guid? AssignedAdminId,
    bool IsAnonymous,
    DateTime CreatedAt);

public record ContentReportPageResponse(List<ContentReportSummaryResponse> Items, int TotalCount, int Page, int PageSize);

public record ModerationNoteResponse(Guid Id, Guid AdminId, string Text, DateTime CreatedAt);

public record ModerationDecisionResponse(
    Guid Id,
    Guid? ReportId,
    string TargetType,
    Guid TargetId,
    string Action,
    string GroundCode,
    bool CountsAsStrike,
    string? PreviousStatus,
    Guid DecidedByAdminId,
    DateTime DecidedAt,
    DateTime? CreatorNotifiedAt,
    StatementOfReasonsResponse Statement);

/// <summary>Admin: one report with the reporter's contact details (never shown to the creator), notes and decisions.</summary>
public record ContentReportDetailResponse(
    Guid Id,
    string Reason,
    string Status,
    string Priority,
    Guid? AssignedAdminId,
    Guid? ReporterUserId,
    string? ReporterName,
    string? ReporterEmail,
    bool GoodFaithConfirmed,
    string ExplanationText,
    string? ClaimedWorkUrl,
    string? ImpersonatedPartyName,
    DateTime CreatedAt,
    DateTime? ReporterNotifiedAt,
    ModerationTargetResponse? Target,
    int OtherOpenReportsOnTarget,
    List<ModerationNoteResponse> Notes,
    List<ModerationDecisionResponse> Decisions);

public record ModerationFlagResponse(Guid Id, string Type, string TargetType, Guid TargetId, string Detail, string Status, DateTime CreatedAt);

public record ModerationAppealResponse(
    Guid Id,
    Guid DecisionId,
    string AppealText,
    Guid AppealedByUserId,
    DateTime AppealedAt,
    string Status,
    DateTime? DecidedAt,
    string? OutcomeNote,
    ModerationDecisionResponse Decision);

public record ProtectedNameResponse(Guid Id, string DisplayName, string NormalizedName, DateTime AddedAt);

/// <summary>Admin: a creator's suspension state and strike count, for the per-creator admin page.</summary>
public record CreatorModerationStatusResponse(Guid ArtistId, bool IsSuspended, DateTime? SuspendedAt, int Strikes, int OpenFlags);

/// <summary>A creator's view of a decision on their own content: the frozen statement and where their appeal stands.</summary>
public record ModerationNoticeResponse(
    Guid DecisionId,
    string Action,
    DateTime DecidedAt,
    StatementOfReasonsResponse Statement,
    bool CanAppeal,
    DateTime? AppealDeadline,
    string? AppealStatus,
    string? AppealOutcomeNote);
