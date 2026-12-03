using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Artists.Queries;

public record GetMyArtistQuery : IRequest<ArtistResponse>;

public class GetMyArtistHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetMyArtistQuery, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(GetMyArtistQuery query, CancellationToken ct)
    {
        Artist? artist = await db.Artists
            .FirstOrDefaultAsync(a => a.UserId == currentUser.UserId, ct);

        if (artist is null)
            throw new NotFoundException(nameof(Artist), currentUser.UserId);

        // SF3 (D29): only the owner's own read carries the suspension (the creator UI turns read-only).
        return ArtistMapping.Map(artist) with { IsSuspended = artist.IsSuspended };
    }
}
