using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.ConductReports;

/// <summary>
/// Shared by every handler that loads a single ConductReport by id — centralizes both read
/// authorization (ConductReport.IsReadableBy) and the severity-gated write rule, the same
/// reasoning FeedbackAccessGuard gives for FeedbackReport: one place, not N copies that can
/// drift.
/// </summary>
internal static class ConductReportAuthorizationGuard
{
    /// <summary>
    /// The report, when the caller may read it (ConductReport.IsReadableBy). A report that exists but is not
    /// readable answers the same NotFoundException as one that does not exist (404, never 403: OwnershipGuard's rule).
    /// </summary>
    public static async Task<ConductReport> LoadReadableReportAsync(
        IAppDbContext db, Guid reportId, ICurrentUser user, CancellationToken ct)
    {
        ConductReport report = await db.ConductReports.FirstOrDefaultAsync(r => r.Id == reportId, ct)
            ?? throw new NotFoundException(nameof(ConductReport), reportId);

        Guid? callerArtistId = null;
        if (string.Equals(user.Role, "creator", StringComparison.OrdinalIgnoreCase))
        {
            Artist? me = await db.Artists.FirstOrDefaultAsync(a => a.UserId == user.UserId, ct);
            callerArtistId = me?.Id;
        }

        if (!report.IsReadableBy(callerArtistId, user.Role))
            throw new NotFoundException(nameof(ConductReport), reportId);

        return report;
    }

    /// <summary>Only the admin changes a report's status. The template also let a studio owner resolve a
    /// standard-severity report about their own studio; studios went with tenancy (P2). The reported creator may
    /// read a report about themselves, never resolve it.</summary>
    public static void EnsureCanChangeStatus(ConductReport report, ICurrentUser user)
    {
        if (string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)) return;

        throw new ForbiddenException("Conduct reports can only be resolved by platform staff.");
    }
}
