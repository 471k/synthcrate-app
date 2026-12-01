using MediatR;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Artists.Queries;

public record GetArtistQuery(Guid Id) : IRequest<ArtistResponse>;

/// <summary>
/// A creator profile with its private fields (email), for its owner or an admin only (CP6, D16): anyone else gets 404
/// through <see cref="OwnershipGuard"/>. The public view of a creator is the public creator payload, which has no email.
/// </summary>
public class GetArtistHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetArtistQuery, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(GetArtistQuery query, CancellationToken ct)
    {
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, query.Id, currentUser, ct);
        return ArtistMapping.Map(artist);
    }
}
