using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.PromoCodes.Commands;

public record CreatePromoCodeCommand(CreatePromoCodeRequest Request) : IRequest<PromoCodeResponse>;

public class CreatePromoCodeHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<CreatePromoCodeCommand, PromoCodeResponse>
{
    public async Task<PromoCodeResponse> Handle(CreatePromoCodeCommand command, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        CreatePromoCodeRequest req = command.Request;

        PromoCode promoCode = new()
        {
            StudioId = studioId,
            Code = req.Code.Trim().ToUpperInvariant(),
            AmountFixed = req.AmountFixed,
            AmountPercent = req.AmountPercent,
            IsActive = req.IsActive,
            ExpiresAt = req.ExpiresAt,
            MaxRedemptions = req.MaxRedemptions,
        };

        db.PromoCodes.Add(promoCode);
        await db.SaveChangesAsync(ct);

        return Map(promoCode);
    }

    internal static PromoCodeResponse Map(PromoCode p) => new(
        p.Id, p.StudioId, p.Code,
        p.AmountFixed, p.AmountPercent,
        p.IsActive, p.ExpiresAt, p.MaxRedemptions, p.RedemptionCount,
        p.CreatedAt, p.UpdatedAt);
}
