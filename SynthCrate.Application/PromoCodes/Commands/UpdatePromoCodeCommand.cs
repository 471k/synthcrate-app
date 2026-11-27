using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.PromoCodes.Commands;

public record UpdatePromoCodeCommand(Guid Id, UpdatePromoCodeRequest Request) : IRequest<PromoCodeResponse>;

// Scoped explicitly to the caller's (dormant) studio. The template relied on the tenant query filter for this;
// with the filter gone (P2) an unscoped read would reach every studio's codes.
public class UpdatePromoCodeHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<UpdatePromoCodeCommand, PromoCodeResponse>
{
    public async Task<PromoCodeResponse> Handle(UpdatePromoCodeCommand command, CancellationToken ct)
    {
        UpdatePromoCodeRequest req = command.Request;

        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);
        PromoCode? promoCode = await db.PromoCodes
            .FirstOrDefaultAsync(p => p.Id == command.Id && p.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(PromoCode), command.Id);

        promoCode.Code = req.Code.Trim().ToUpperInvariant();
        promoCode.AmountFixed = req.AmountFixed;
        promoCode.AmountPercent = req.AmountPercent;
        promoCode.IsActive = req.IsActive;
        promoCode.ExpiresAt = req.ExpiresAt;
        promoCode.MaxRedemptions = req.MaxRedemptions;
        promoCode.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        return CreatePromoCodeHandler.Map(promoCode);
    }
}
