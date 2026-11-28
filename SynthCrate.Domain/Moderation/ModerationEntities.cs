using System.Globalization;
using System.Text;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Moderation;

public enum ContentReportStatus
{
    Open,
    Triaged,
    Actioned,
    Dismissed,
}

public enum ReportPriority
{
    Normal,
    High,
}

public enum AppealStatus
{
    Pending,
    Upheld,
    Rejected,
}

/// <summary>
/// A moderation decision (risk-areas P5.1) with its statement of reasons frozen at decision time
/// (<see cref="StatementOfReasonsSnapshot"/>, JSON), so later wording changes never alter what the creator was told.
/// <see cref="PreviousStatus"/> records what the target was before, for the record; the restore itself uses the
/// target's own remembered status (P1.2). Admin-initiated decisions have no report.
/// </summary>
public class ModerationDecision
{
    private ModerationDecision() { }

    public ModerationDecision(
        Guid? reportId, ModerationTargetType targetType, Guid targetId, Guid? creatorArtistId, ModerationAction action, ModerationGroundCode groundCode,
        string factsAndCircumstances, bool countsAsStrike, string territorialScope, string redressInfoText, string? previousStatus,
        Guid decidedByAdminId, DateTime decidedAt)
    {
        ReportId = reportId;
        TargetType = targetType;
        TargetId = targetId;
        CreatorArtistId = creatorArtistId;
        Action = action;
        GroundCode = groundCode;
        FactsAndCircumstances = factsAndCircumstances.Trim();
        BasedOnNotice = reportId is not null;
        AutomatedMeans = false;
        CountsAsStrike = countsAsStrike && action is not ModerationAction.Dismiss;
        TerritorialScope = string.IsNullOrWhiteSpace(territorialScope) ? GlobalScope : territorialScope.Trim();
        RedressInfoText = redressInfoText;
        PreviousStatus = previousStatus;
        DecidedByAdminId = decidedByAdminId;
        DecidedAt = decidedAt;
    }

    public const string GlobalScope = "global";

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? ReportId { get; private set; }
    public ModerationTargetType TargetType { get; private set; }
    public Guid TargetId { get; private set; }

    /// <summary>The creator who owned the target at decision time: whose notices it appears in, and whose strikes it counts toward.</summary>
    public Guid? CreatorArtistId { get; private set; }

    public ModerationAction Action { get; private set; }
    public ModerationGroundCode GroundCode { get; private set; }
    public string FactsAndCircumstances { get; private set; } = string.Empty;
    public bool BasedOnNotice { get; private set; }
    public bool AutomatedMeans { get; private set; }
    public string TerritorialScope { get; private set; } = GlobalScope;
    public string StatementOfReasonsSnapshot { get; private set; } = "{}";
    public string RedressInfoText { get; private set; } = string.Empty;
    public string? PreviousStatus { get; private set; }
    public bool CountsAsStrike { get; private set; }
    public Guid DecidedByAdminId { get; private set; }
    public DateTime DecidedAt { get; private set; }
    public DateTime? CreatorNotifiedAt { get; private set; }

    /// <summary>Set once, when the decision is made. A second call is refused so the statement cannot drift.</summary>
    public void FreezeStatement(string json)
    {
        if (StatementOfReasonsSnapshot != "{}")
            throw new BusinessRuleViolationException("The statement of reasons is frozen once the decision is made.");
        StatementOfReasonsSnapshot = json;
    }

    public void MarkCreatorNotified(DateTime now) => CreatorNotifiedAt = now;

    /// <summary>Only decisions that restrict something can be appealed; a dismissal changes nothing for the creator.</summary>
    public bool IsAppealable => Action is not ModerationAction.Dismiss;

    /// <summary>Decisions that make the target, or the creator's whole catalog, invisible.</summary>
    public bool ChangesVisibility => Action is ModerationAction.Hide or ModerationAction.TakeDown or ModerationAction.Suspend;
}

/// <summary>A creator's appeal against a decision on their content (risk-areas P5.1). One per decision; text only (F16).</summary>
public class ModerationAppeal
{
    private ModerationAppeal() { }

    public ModerationAppeal(Guid decisionId, string appealText, Guid appealedByUserId, DateTime appealedAt)
    {
        DecisionId = decisionId;
        AppealText = appealText.Trim();
        AppealedByUserId = appealedByUserId;
        AppealedAt = appealedAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DecisionId { get; private set; }
    public string AppealText { get; private set; } = string.Empty;
    public Guid AppealedByUserId { get; private set; }
    public DateTime AppealedAt { get; private set; }
    public AppealStatus Status { get; private set; } = AppealStatus.Pending;
    public Guid? DecidedByAdminId { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public string? OutcomeNote { get; private set; }

    public void Decide(bool upheld, Guid adminId, string? outcomeNote, DateTime now)
    {
        if (Status != AppealStatus.Pending) throw new ConflictException("This appeal has already been decided.");
        Status = upheld ? AppealStatus.Upheld : AppealStatus.Rejected;
        DecidedByAdminId = adminId;
        DecidedAt = now;
        OutcomeNote = string.IsNullOrWhiteSpace(outcomeNote) ? null : outcomeNote.Trim();
    }
}

/// <summary>An internal note on a report (risk-areas P5.1). Admins only; never shown to the reporter or the creator.</summary>
public class ModerationNote
{
    private ModerationNote() { }

    public ModerationNote(Guid reportId, Guid adminId, string text, DateTime createdAt)
    {
        ReportId = reportId;
        AdminId = adminId;
        Text = text.Trim();
        CreatedAt = createdAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ReportId { get; private set; }
    public Guid AdminId { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
}

/// <summary>
/// A name admins protect against impersonation (risk-areas P5.1). Starts empty. An exact match of the normalised form
/// raises a <c>ProtectedNameMatch</c> flag; it never blocks (what counts as impersonation is Legal's call, F2).
/// </summary>
public class ProtectedName
{
    private ProtectedName() { }

    public ProtectedName(string displayName, Guid addedByAdminId, DateTime addedAt)
    {
        DisplayName = displayName.Trim();
        NormalizedName = NameNormalizer.Normalize(displayName);
        if (NormalizedName.Length == 0) throw new BusinessRuleViolationException("Enter a name with at least one letter or digit.");
        AddedByAdminId = addedByAdminId;
        AddedAt = addedAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public string NormalizedName { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public Guid AddedByAdminId { get; private set; }
    public DateTime AddedAt { get; private set; }
}

/// <summary>Case-folds, strips diacritics, and drops punctuation and spaces: "Daft Púnk!" and "daft-punk" match.</summary>
public static class NameNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string decomposed = value.Normalize(NormalizationForm.FormD);
        StringBuilder sb = new(decomposed.Length);
        foreach (char c in decomposed)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
