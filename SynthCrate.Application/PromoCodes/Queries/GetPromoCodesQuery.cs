using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.PromoCodes.Commands;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.PromoCodes.Queries;

public record GetPromoCodesQuery : IRequest<List<PromoCodeResponse>>;

// Scoped explicitly to the caller's (dormant) studio. The template relied on the tenant query filter for this;
// with the filter gone (P2) an unscoped read would reach every studio's codes.
public class GetPromoCodesHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetPromoCodesQuery, List<PromoCodeResponse>>
{
    public async Task<List<PromoCodeResponse>> Handle(GetPromoCodesQuery query, CancellationToken ct)
    {
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);
        return await db.PromoCodes
            .Where(p => p.StudioId == studioId)
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.CreatedAt)
            .Select(p => CreatePromoCodeHandler.Map(p))
            .ToListAsync(ct);
    }
}
