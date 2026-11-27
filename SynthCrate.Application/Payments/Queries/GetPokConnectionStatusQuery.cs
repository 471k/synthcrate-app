using MediatR;
using SynthCrate.Application.Payments;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Payments.Queries;

public record GetPokConnectionStatusQuery : IRequest<PokConnectionStatusResponse>;

public class GetPokConnectionStatusHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetPokConnectionStatusQuery, PokConnectionStatusResponse>
{
    public async Task<PokConnectionStatusResponse> Handle(GetPokConnectionStatusQuery query, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        (bool connected, string? merchantId) = await PokConnectionCheck.ResolveAsync(db, studioId, ct);
        return new PokConnectionStatusResponse(connected, merchantId);
    }
}
