using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Artists.Commands;

public record UpdateArtistPortfolioCommand(Guid Id, UpdateArtistPortfolioRequest Request) : IRequest<ArtistResponse>;

public class UpdateArtistPortfolioHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateArtistPortfolioCommand, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(UpdateArtistPortfolioCommand command, CancellationToken ct)
    {
        // The creator who owns the profile, or an admin; anyone else gets 404 (OwnershipGuard). The template let any
        // studio owner through and relied on the tenant filter to keep them inside their studio.
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, command.Id, currentUser, ct);

        // Sync PortfolioImage rows: preserve existing (to keep their reviews and pick
        // up any style change), add new, remove stale.
        List<PortfolioImage> existing = await db.PortfolioImages
            .Where(p => p.ArtistId == command.Id)
            .ToListAsync(ct);

        Dictionary<string, PortfolioImageInput> incomingByUrl = command.Request.Images
            .ToDictionary(i => i.ImageUrl, i => i);

        // Delete removed images — cascade removes their reviews.
        List<PortfolioImage> toRemove = existing.Where(p => !incomingByUrl.ContainsKey(p.ImageUrl)).ToList();
        db.PortfolioImages.RemoveRange(toRemove);

        Dictionary<string, PortfolioImage> existingByUrl = existing.ToDictionary(p => p.ImageUrl);
        foreach (PortfolioImageInput input in command.Request.Images)
        {
            if (existingByUrl.TryGetValue(input.ImageUrl, out PortfolioImage? kept))
            {
                kept.Style = input.Style;
                kept.Category = input.Category;
            }
            else
            {
                db.PortfolioImages.Add(new PortfolioImage
                {
                    ArtistId = artist.Id,
                    ImageUrl = input.ImageUrl,
                    Style = input.Style,
                    Category = input.Category,
                });
            }
        }

        artist.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        // Reload with portfolio for mapping.
        Artist updated = await db.Artists
            .Include(a => a.Portfolio)
            .FirstAsync(a => a.Id == command.Id, ct);

        return ArtistMapping.Map(updated);
    }
}
