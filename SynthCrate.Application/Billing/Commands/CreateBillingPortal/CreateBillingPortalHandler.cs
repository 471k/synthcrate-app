using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Billing.Commands.CreateBillingPortal;

public sealed class CreateBillingPortalHandler(
    IAppDbContext db,
    IDormantStudioContext dormantStudio,
    IStripeBillingService billing,
    ILogger<CreateBillingPortalHandler> logger)
    : IRequestHandler<CreateBillingPortalCommand, CreateBillingPortalResult>
{
    public async Task<CreateBillingPortalResult> Handle(
        CreateBillingPortalCommand command,
        CancellationToken cancellationToken)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(cancellationToken);

        // Tenant-scoped — global query filters ensure we only see this studio's subscription.
        Domain.Entities.Subscription? sub = await db.Subscriptions
            .Include(s => s.Studio)
            .Where(s => s.StudioId == studioId)
            .FirstOrDefaultAsync(cancellationToken);

        if (sub is null || sub.Studio.StripeCustomerId is null)
            throw new NotFoundException(nameof(Domain.Entities.Subscription), studioId);

        string portalUrl = await billing.CreatePortalSessionAsync(
            sub.Studio.StripeCustomerId,
            command.ReturnUrl,
            cancellationToken);

        logger.LogInformation(
            "Billing portal session created for studio {@StudioId}", studioId);

        return new CreateBillingPortalResult(portalUrl);
    }
}
