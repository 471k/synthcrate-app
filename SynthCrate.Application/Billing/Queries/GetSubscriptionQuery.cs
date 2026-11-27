using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Billing.Queries;

public record GetSubscriptionQuery : IRequest<SubscriptionResponse>;

public class GetSubscriptionHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetSubscriptionQuery, SubscriptionResponse>
{
    public async Task<SubscriptionResponse> Handle(GetSubscriptionQuery query, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        Domain.Entities.Subscription subscription = await db.Subscriptions
            .Include(s => s.Studio)
            .FirstOrDefaultAsync(s => s.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(Domain.Entities.Subscription), studioId);

        return CreateSubscriptionHandler.Map(subscription);
    }
}
