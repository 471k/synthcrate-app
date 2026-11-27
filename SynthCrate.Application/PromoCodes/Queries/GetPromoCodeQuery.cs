using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.PromoCodes.Commands;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.PromoCodes.Queries;

public record GetPromoCodeQuery(Guid Id) : IRequest<PromoCodeResponse>;

// Scoped explicitly to the caller's (dormant) studio. The template relied on the tenant query filter for this;
// with the filter gone (P2) an unscoped read would reach every studio's codes.
public class GetPromoCodeHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetPromoCodeQuery, PromoCodeResponse>
{
    public async Task<PromoCodeResponse> Handle(GetPromoCodeQuery query, CancellationToken ct)
    {
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);
        PromoCode? promoCode = await db.PromoCodes
            .FirstOrDefaultAsync(p => p.Id == query.Id && p.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(PromoCode), query.Id);

        return CreatePromoCodeHandler.Map(promoCode);
    }
}
