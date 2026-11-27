using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Hubs;

// A support ticket is a private two-party conversation, so JoinTicket validates ownership
// (FeedbackReport.IsAccessibleBy: the submitter or an admin) before adding the caller to the
// group — a leaked/guessed ticket id must not grant access to message content. ICurrentUser
// is not populated for hub invocations, so claims are read directly from Context.User,
// matching CurrentUserService's own extraction logic.
[Authorize]
public class SupportHub(IAppDbContext db) : Hub
{
    public async Task JoinTicket(string feedbackReportId)
    {
        if (!Guid.TryParse(feedbackReportId, out Guid reportId)) return;

        Guid userId = Guid.TryParse(
            Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out Guid uid) ? uid : Guid.Empty;
        string role = Context.User?.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        if (userId == Guid.Empty) return;

        FeedbackReport? report = await db.FeedbackReports.FirstOrDefaultAsync(r => r.Id == reportId);
        if (report is null || !report.IsAccessibleBy(userId, role)) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, $"ticket:{feedbackReportId}");
    }

    public async Task LeaveTicket(string feedbackReportId) =>
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"ticket:{feedbackReportId}");
}
