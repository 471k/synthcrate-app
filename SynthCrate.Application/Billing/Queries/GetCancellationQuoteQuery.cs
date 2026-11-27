using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Platform.Revenue;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Billing.Queries;

/// <summary>The quote an owner sees before confirming a cancellation — computed with the exact
/// same YearlyRefundCalculator that the cancel commands use, so the number shown is always the
/// number actually refunded. Monthly and cash-billed subscriptions report a zero-refund quote
/// (their cancellation policy is "no refund" by design, not an edge case of the formula).</summary>
public record GetCancellationQuoteQuery : IRequest<CancellationQuoteResponse>;

public class GetCancellationQuoteHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetCancellationQuoteQuery, CancellationQuoteResponse>
{
    public async Task<CancellationQuoteResponse> Handle(GetCancellationQuoteQuery query, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        Subscription subscription = await db.Subscriptions
            .FirstOrDefaultAsync(s => s.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(Subscription), studioId);

        // Built by CancellationQuotes, the same builder the cancel command uses to check that the
        // quote it is about to honour is still this one (E05b-2). Monthly (card-billed) and
        // cash-billed subscriptions report a zero-refund quote: A3, no refund formula.
        SubscriptionInvoicePayment? invoice = await CancellationQuotes.LatestInvoiceAsync(db, subscription, ct);
        return CancellationQuotes.Build(subscription, invoice, DateTime.UtcNow).Response;
    }
}
