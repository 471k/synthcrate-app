namespace SynthCrate.Contracts.Requests;

/// <summary>
/// Report content (risk-areas P5.3), anonymous or signed in. <c>TargetType</c>: Track, Release or CreatorProfile.
/// <c>Reason</c>: Impersonation, RightsClaim, HatefulContent, Spam or Other. Rights claims and impersonation need
/// <c>ReporterName</c>, <c>ReporterEmail</c> and <c>GoodFaithConfirmed</c>. <c>Website</c> is the honeypot: a person
/// never fills it, so a filled one is accepted and discarded.
/// </summary>
public record FileContentReportRequest(
    string TargetType,
    Guid TargetId,
    string Reason,
    string ExplanationText,
    string? ReporterName = null,
    string? ReporterEmail = null,
    bool GoodFaithConfirmed = false,
    string? ClaimedWorkUrl = null,
    string? ImpersonatedPartyName = null,
    string? Website = null);

/// <summary>Admin: assign a report to an admin; null <c>AdminId</c> assigns it to the caller, <c>Unassign</c> clears it.</summary>
public record AssignReportRequest(Guid? AdminId = null, bool Unassign = false);

public record AddModerationNoteRequest(string Text);

/// <summary>
/// Admin: a moderation decision. On a report, the target comes from the report; admin-initiated decisions name it.
/// <c>Action</c>: Dismiss, Hide, TakeDown, Warn or Suspend. <c>GroundCode</c>: a <c>ModerationGroundCode</c>.
/// </summary>
public record ModerationDecisionRequest(
    string Action,
    string GroundCode,
    string FactsAndCircumstances,
    bool CountsAsStrike = false,
    string? TerritorialScope = null,
    string? TargetType = null,
    Guid? TargetId = null);

/// <summary>Admin: suspend a creator. Creates a Suspend decision with its statement of reasons.</summary>
public record SuspendCreatorRequest(string GroundCode, string FactsAndCircumstances, bool CountsAsStrike = true);

public record DecideAppealRequest(bool Upheld, string? OutcomeNote = null);

public record AddProtectedNameRequest(string DisplayName);

public record SubmitAppealRequest(string AppealText);
