using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Feedback.Commands;

public record PostFeedbackMessageCommand(Guid FeedbackReportId, PostFeedbackMessageRequest Request)
    : IRequest<FeedbackMessageResponse>;

public class PostFeedbackMessageHandler(
    IAppDbContext db,
    ICurrentUser user,
    IRealtimeNotifier realtime)
    : IRequestHandler<PostFeedbackMessageCommand, FeedbackMessageResponse>
{
    public async Task<FeedbackMessageResponse> Handle(PostFeedbackMessageCommand command, CancellationToken ct)
    {
        FeedbackReport report = await FeedbackAccessGuard.LoadAccessibleReportAsync(
            db, command.FeedbackReportId, user, ct);

        FeedbackMessage message = FeedbackMessage.Create(
            report.Id, user.UserId, user.Role, command.Request.Body);
        db.FeedbackMessages.Add(message);

        // Replying to a closed ticket reopens it — the submitter is signaling it isn't actually resolved.
        // Admin replies don't reopen (admin is the one closing it).
        bool isSubmitterReply = !string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase);
        if (isSubmitterReply && report.Status is FeedbackStatus.Resolved or FeedbackStatus.Dismissed)
        {
            report.UpdateStatus(FeedbackStatus.Open, report.AdminNote);
        }

        await db.SaveChangesAsync(ct);

        FeedbackMessageResponse response = Map(message);
        await realtime.NotifyTicketAsync(report.Id, "SupportMessageReceived", response, ct);

        return response;
    }

    internal static FeedbackMessageResponse Map(FeedbackMessage m) =>
        new(m.Id, m.FeedbackReportId, m.AuthorUserId, m.AuthorRole, m.Body, m.CreatedAt);
}
