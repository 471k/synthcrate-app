using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.ConductReports.Queries;

// Admin-facing read of every report. No IgnoreQueryFilters() needed — ConductReport has no query filter.
// Filterable by category, status and the reported creator (artistId), following GetFeedbackReportsHandler's
// filter-chain shape. The template filtered by studio; studios went with tenancy (P2).
public record GetConductReportsQuery(
    string? Category = null, string? Status = null, Guid? ArtistId = null)
    : IRequest<List<ConductReportResponse>>;

public class GetConductReportsHandler(IAppDbContext db)
    : IRequestHandler<GetConductReportsQuery, List<ConductReportResponse>>
{
    public async Task<List<ConductReportResponse>> Handle(GetConductReportsQuery query, CancellationToken ct)
    {
        IQueryable<ConductReport> q = db.ConductReports.OrderByDescending(r => r.CreatedAt);

        if (!string.IsNullOrEmpty(query.Category) && Enum.TryParse(query.Category, true, out ReportCategory category))
            q = q.Where(r => r.Category == category);

        if (!string.IsNullOrEmpty(query.Status) && Enum.TryParse(query.Status, true, out ReportStatus status))
            q = q.Where(r => r.Status == status);

        if (query.ArtistId is Guid artistId)
            q = q.Where(r => r.ArtistId == artistId);

        // Full reporter identity included — admin is always authorized to see it.
        return await ConductReportProjections.ToFullResponseAsync(q, db, ct);
    }
}
