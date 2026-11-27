using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Billing.Commands;

public record CancelPlanChangeCommand : IRequest<SubscriptionResponse>;

/// <summary>Cancels a scheduled downgrade — the studio stays on its current plan.</summary>
public class CancelPlanChangeHandler(
    IAppDbContext db,
    IDormantStudioContext dormantStudio,
    IStripeBillingService billing,
    ILogger<CancelPlanChangeHandler> logger)
    : IRequestHandler<CancelPlanChangeCommand, SubscriptionResponse>
{
    public async Task<SubscriptionResponse> Handle(CancelPlanChangeCommand command, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        Subscription subscription = await db.Subscriptions
            .FirstOrDefaultAsync(s => s.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(Subscription), studioId);

        if (subscription.PendingPlanId is null)
            throw new BusinessRuleViolationException("There is no pending plan change to cancel.");

        if (subscription.StripeSubscriptionId is not null)
            await billing.CancelScheduledPriceChangeAsync(subscription.StripeSubscriptionId, ct);

        subscription.PendingPlanId = null;
        subscription.PendingBillingInterval = null;
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Scheduled plan change cancelled for studio {@StudioId}", subscription.StudioId);

        return CreateSubscriptionHandler.Map(subscription);
    }
}
