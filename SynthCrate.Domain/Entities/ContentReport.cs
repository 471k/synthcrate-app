using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A report about content (risk-areas P5.1): a track, release or creator profile (comments and playlists don't exist
/// yet). Adapted in place from the template's <c>ConductReport</c> (same table, renamed <c>content_reports</c>).
/// Anyone may file one, signed in or not. Rights claims and impersonation reports need the reporter's name, email
/// and a good-faith statement. The email lives in this row only: it is never logged and never shown to the
/// reported creator. Free-text and URL fields are stored, never fetched. No query filter: only admins read reports.
/// </summary>
public class ContentReport
{
    private ContentReport() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public ModerationTargetType TargetType { get; private set; }
    public Guid TargetId { get; private set; }
    public ReportReason Reason { get; private set; }
    public Guid? ReporterUserId { get; private set; }
    public string? ReporterName { get; private set; }
    public string? ReporterEmail { get; private set; }
    public bool GoodFaithConfirmed { get; private set; }
    public string ExplanationText { get; private set; } = string.Empty;
    public string? ClaimedWorkUrl { get; private set; }
    public string? ImpersonatedPartyName { get; private set; }
    public ContentReportStatus Status { get; private set; } = ContentReportStatus.Open;
    public ReportPriority Priority { get; private set; }
    public Guid? AssignedAdminId { get; private set; }

    /// <summary>HMAC of the truncated client address (the play pepper); empty when the pepper is not configured.</summary>
    public string SourceIpHash { get; private set; } = string.Empty;

    public string DeviceHash { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReporterNotifiedAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    /// <summary>Rights claims and impersonation reports are notices with legal weight: contact details and good faith.</summary>
    public static bool NeedsContactDetails(ReportReason reason) => reason is ReportReason.RightsClaim or ReportReason.Impersonation;

    public static ContentReport File(
        ModerationTargetType targetType, Guid targetId, ReportReason reason, Guid? reporterUserId, string? reporterName,
        string? reporterEmail, bool goodFaithConfirmed, string explanationText, string? claimedWorkUrl,
        string? impersonatedPartyName, string sourceIpHash, string deviceHash, DateTime now)
    {
        string? name = Clean(reporterName);
        string? email = Clean(reporterEmail);
        if (NeedsContactDetails(reason) && (name is null || email is null || !goodFaithConfirmed))
            throw new BusinessRuleViolationException("Rights claims and impersonation reports need your name, your email and the good-faith statement.");

        return new ContentReport
        {
            TargetType = targetType,
            TargetId = targetId,
            Reason = reason,
            ReporterUserId = reporterUserId,
            ReporterName = name,
            ReporterEmail = email,
            GoodFaithConfirmed = goodFaithConfirmed,
            ExplanationText = explanationText.Trim(),
            ClaimedWorkUrl = Clean(claimedWorkUrl),
            ImpersonatedPartyName = Clean(impersonatedPartyName),
            Priority = NeedsContactDetails(reason) ? ReportPriority.High : ReportPriority.Normal,
            SourceIpHash = sourceIpHash,
            DeviceHash = deviceHash,
            CreatedAt = now,
        };
    }

    public bool IsClosed => Status is ContentReportStatus.Actioned or ContentReportStatus.Dismissed;

    /// <summary>Assigns the report (null unassigns) and moves an open report to Triaged.</summary>
    public void Assign(Guid? adminId)
    {
        AssignedAdminId = adminId;
        if (Status == ContentReportStatus.Open && adminId is not null) Status = ContentReportStatus.Triaged;
    }

    /// <summary>A decision closes the report: Dismissed for a dismissal, Actioned for anything else.</summary>
    public void Close(ModerationAction action, DateTime now)
    {
        Status = action == ModerationAction.Dismiss ? ContentReportStatus.Dismissed : ContentReportStatus.Actioned;
        ClosedAt = now;
    }

    public void MarkReporterNotified(DateTime now) => ReporterNotifiedAt = now;

    /// <summary>
    /// The reporter deleted their account: the report stays (it records what was reported) and drops the reporter's
    /// name and email (risk-areas P1.7).
    /// </summary>
    public void AnonymiseReporter()
    {
        ReporterName = null;
        ReporterEmail = null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
