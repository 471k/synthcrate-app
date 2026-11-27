using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.Application.ConductReports;

/// <summary>
/// Shared join + response mapping for every ConductReport read (creator, admin). The entity stores only the
/// ArtistId, so every caller needs the same join against Artists to render ArtistName — centralized here so a
/// future caller can't forget it.
///
/// The Artists join keeps IgnoreQueryFilters() (extraction 2.1 item 6: existing calls stay): a report about a
/// soft-deleted creator still names them. It only widens the *lookup*, never which ConductReport rows are visible;
/// the outer query is already scoped to the caller before this join runs.
/// </summary>
internal static class ConductReportProjections
{
    private sealed record Joined(
        Guid Id,
        Guid ArtistId,
        string? ArtistFirstName,
        string? ArtistLastName,
        ReportCategory Category,
        string Reason,
        List<string> AttachmentUrls,
        ReportStatus Status,
        string? ResolutionNote,
        DateTime? ResolvedAt,
        DateTime CreatedAt,
        Guid ReporterUserId,
        string ReporterName);

    private static IQueryable<Joined> Join(IQueryable<ConductReport> reports, IAppDbContext db) =>
        from r in reports
        join a in db.Artists.IgnoreQueryFilters() on r.ArtistId equals a.Id into artistJoin
        from a in artistJoin.DefaultIfEmpty()
        select new Joined(
            r.Id,
            r.ArtistId,
            a == null ? null : a.FirstName,
            a == null ? null : a.LastName,
            r.Category,
            r.Reason,
            r.AttachmentUrls,
            r.Status,
            r.ResolutionNote,
            r.ResolvedAt,
            r.CreatedAt,
            r.ReporterUserId,
            r.ReporterName);

    private static ConductReportResponse Map(Joined j, bool redact) => new(
        j.Id,
        j.ArtistId,
        j.ArtistFirstName is null ? null : $"{j.ArtistFirstName} {j.ArtistLastName}".Trim(),
        j.Category.ToString(),
        ReportCategoryClassifier.IsHighSeverity(j.Category),
        j.Reason,
        j.AttachmentUrls,
        j.Status.ToString(),
        j.ResolutionNote,
        j.ResolvedAt,
        j.CreatedAt,
        redact ? null : j.ReporterUserId,
        redact ? null : j.ReporterName);

    /// <summary>Admin caller — full reporter identity included.</summary>
    public static async Task<List<ConductReportResponse>> ToFullResponseAsync(
        IQueryable<ConductReport> reports, IAppDbContext db, CancellationToken ct)
    {
        List<Joined> joined = await Join(reports, db).ToListAsync(ct);
        return joined.Select(j => Map(j, redact: false)).ToList();
    }

    /// <summary>Creator caller — reporter identity always redacted, regardless of what the
    /// underlying row carries. Never reuse ToFullResponseAsync for this caller.</summary>
    public static async Task<List<ConductReportResponse>> ToRedactedResponseAsync(
        IQueryable<ConductReport> reports, IAppDbContext db, CancellationToken ct)
    {
        List<Joined> joined = await Join(reports, db).ToListAsync(ct);
        return joined.Select(j => Map(j, redact: true)).ToList();
    }
}
