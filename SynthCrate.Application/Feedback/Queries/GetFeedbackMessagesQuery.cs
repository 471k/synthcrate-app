using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Feedback.Queries;

public record GetFeedbackMessagesQuery(Guid FeedbackReportId) : IRequest<List<FeedbackMessageResponse>>;

public class GetFeedbackMessagesHandler(IAppDbContext db, ICurrentUser user)
    : IRequestHandler<GetFeedbackMessagesQuery, List<FeedbackMessageResponse>>
{
    public async Task<List<FeedbackMessageResponse>> Handle(GetFeedbackMessagesQuery query, CancellationToken ct)
    {
        await FeedbackAccessGuard.LoadAccessibleReportAsync(db, query.FeedbackReportId, user, ct);

        return await db.FeedbackMessages
            .Where(m => m.FeedbackReportId == query.FeedbackReportId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new FeedbackMessageResponse(
                m.Id, m.FeedbackReportId, m.AuthorUserId, m.AuthorRole, m.Body, m.CreatedAt))
            .ToListAsync(ct);
    }
}

public class GetFeedbackMessagesValidator : AbstractValidator<GetFeedbackMessagesQuery>
{
    public GetFeedbackMessagesValidator() => RuleFor(x => x.FeedbackReportId).NotEmpty();
}
