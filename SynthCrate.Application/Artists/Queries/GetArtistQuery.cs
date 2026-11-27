using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Application.Artists.Queries;

public record GetArtistQuery(Guid Id) : IRequest<ArtistResponse>;

public class GetArtistHandler(IAppDbContext db)
    : IRequestHandler<GetArtistQuery, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(GetArtistQuery query, CancellationToken ct)
    {
        Artist? artist = await db.Artists
            .Include(a => a.Portfolio)
            .FirstOrDefaultAsync(a => a.Id == query.Id, ct);

        if (artist is null)
            throw new NotFoundException(nameof(Artist), query.Id);

        return ArtistMapping.Map(artist);
    }
}
