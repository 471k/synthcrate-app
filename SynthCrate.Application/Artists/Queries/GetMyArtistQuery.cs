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
            .Include(a => a.Portfolio)
            .FirstOrDefaultAsync(a => a.UserId == currentUser.UserId, ct);

        if (artist is null)
            throw new NotFoundException(nameof(Artist), currentUser.UserId);

        return ArtistMapping.Map(artist);
    }
}
