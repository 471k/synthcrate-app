using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Feedback.Commands;

public record SubmitFeedbackCommand(SubmitFeedbackRequest Request) : IRequest<MyFeedbackReportResponse>;

public class SubmitFeedbackHandler(
    IAppDbContext db,
    ICurrentUser user)
    : IRequestHandler<SubmitFeedbackCommand, MyFeedbackReportResponse>
{
    public async Task<MyFeedbackReportResponse> Handle(SubmitFeedbackCommand command, CancellationToken ct)
    {
        FeedbackType type = Enum.Parse<FeedbackType>(command.Request.Type, ignoreCase: true);

        FeedbackReport report = FeedbackReport.Create(
            submitterUserId: user.UserId,
            submitterRole: user.Role,
            type: type,
            title: command.Request.Title,
            body: command.Request.Body,
            attachmentUrls: command.Request.AttachmentUrls);

        db.FeedbackReports.Add(report);
        await db.SaveChangesAsync(ct);

        return Map(report);
    }

    // Returned to the submitter, so the submitter's shape: no AdminNote.
    internal static MyFeedbackReportResponse Map(FeedbackReport r) => new(
        r.Id,
        r.Type.ToString(),
        r.Title,
        r.Body,
        r.Status.ToString(),
        r.SubmitterRole,
        r.CreatedAt,
        r.ResolvedAt,
        r.AttachmentUrls);
}
