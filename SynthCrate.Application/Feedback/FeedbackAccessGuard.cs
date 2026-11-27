using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Feedback;

/// <summary>
/// Shared by every handler that loads a single FeedbackReport by id and must enforce
/// FeedbackReport.IsAccessibleBy (the submitter or an admin) — centralized so a future handler on this resource
/// can't forget the check. Someone else's ticket answers the same 404 as a missing one (OwnershipGuard's rule).
/// </summary>
internal static class FeedbackAccessGuard
{
    public static async Task<FeedbackReport> LoadAccessibleReportAsync(
        IAppDbContext db, Guid reportId, ICurrentUser user, CancellationToken ct)
    {
        FeedbackReport? report = await db.FeedbackReports
            .FirstOrDefaultAsync(r => r.Id == reportId, ct);

        if (report is null || !report.IsAccessibleBy(user.UserId, user.Role))
            throw new NotFoundException(nameof(FeedbackReport), reportId);

        return report;
    }
}
