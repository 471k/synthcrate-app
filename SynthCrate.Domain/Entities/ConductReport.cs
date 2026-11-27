using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A report of misconduct against a creator (an Artist row). No EF Core query filter is registered; who may
/// read a report is decided by <see cref="IsReadableBy"/> in the handlers. Nothing files a report today: the
/// template's filing path was gated on a completed appointment and went with P1; the moderation work in the
/// risk-areas run brings a new one.
/// </summary>
public class ConductReport
{
    private ConductReport() { }

    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>The reported creator.</summary>
    public Guid ArtistId { get; private set; }

    /// <summary>Never exposed in a response the reported creator can read — see
    /// ConductReportProjections and ConductReportResponse mapping. Admin always sees it.</summary>
    public Guid ReporterUserId { get; private set; }
    public string ReporterName { get; private set; } = string.Empty;

    public ReportCategory Category { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    /// <summary>Optional evidence — screenshots/short clips, same R2 presign flow and cap (3)
    /// as FeedbackReport.AttachmentUrls.</summary>
    public List<string> AttachmentUrls { get; private set; } = [];

    public ReportStatus Status { get; private set; } = ReportStatus.Open;
    public string? ResolutionNote { get; private set; }
    public DateTime? ResolvedAt { get; private set; }

    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public static ConductReport ForArtist(
        Guid artistId,
        Guid reporterUserId,
        string reporterName,
        ReportCategory category,
        string reason,
        IReadOnlyList<string>? attachmentUrls = null) =>
        new()
        {
            ArtistId = artistId,
            ReporterUserId = reporterUserId,
            ReporterName = reporterName.Trim(),
            Category = category,
            Reason = reason.Trim(),
            AttachmentUrls = attachmentUrls?.ToList() ?? [],
        };

    /// <summary>
    /// The reporter deleted their account: the report stays with its ids (it records what the reported creator did)
    /// and drops the reporter's name (risk-areas P1.7).
    /// </summary>
    public void AnonymiseReporter() => ReporterName = string.Empty;

    public void UpdateStatus(ReportStatus status, string? resolutionNote)
    {
        Status = status;
        ResolutionNote = resolutionNote?.Trim();
        ResolvedAt = status is ReportStatus.Resolved or ReportStatus.Dismissed
            ? DateTime.UtcNow
            : null;
    }

    /// <summary>Admin: always. Creator: only reports about their own Artist row. Nobody else: the template's
    /// studio-owner read went with the studios (P2).</summary>
    public bool IsReadableBy(Guid? callerArtistId, string role)
    {
        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(role, "creator", StringComparison.OrdinalIgnoreCase))
            return callerArtistId is not null && ArtistId == callerArtistId;
        return false;
    }
}
