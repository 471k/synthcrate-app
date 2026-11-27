using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.PromoCodes.Commands;

public record DeletePromoCodeCommand(Guid Id) : IRequest;

// Scoped explicitly to the caller's (dormant) studio. The template relied on the tenant query filter for this;
// with the filter gone (P2) an unscoped read would reach every studio's codes.
public class DeletePromoCodeHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<DeletePromoCodeCommand>
{
    public async Task Handle(DeletePromoCodeCommand command, CancellationToken ct)
    {
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);
        PromoCode? promoCode = await db.PromoCodes
            .FirstOrDefaultAsync(p => p.Id == command.Id && p.StudioId == studioId, ct)
            ?? throw new NotFoundException(nameof(PromoCode), command.Id);

        promoCode.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
