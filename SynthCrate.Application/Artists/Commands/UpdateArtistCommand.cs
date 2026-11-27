using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Utilities;

namespace SynthCrate.Application.Artists.Commands;

public record UpdateArtistCommand(Guid Id, UpdateArtistRequest Request) : IRequest<ArtistResponse>;

public class UpdateArtistHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateArtistCommand, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(UpdateArtistCommand command, CancellationToken ct)
    {
        UpdateArtistRequest req = command.Request;

        // The creator who owns the profile, or an admin; anyone else gets 404 (OwnershipGuard). The template let any
        // studio owner through and relied on the tenant filter to keep them inside their studio.
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(
            db.Artists.Include(a => a.Portfolio), command.Id, currentUser, ct);

        bool emailTaken = await db.Artists.AnyAsync(a => a.Email == req.Email && a.Id != command.Id, ct);
        if (emailTaken)
            throw new BusinessRuleViolationException($"An artist with email '{req.Email}' already exists.");

        artist.FirstName = req.FirstName;
        artist.LastName = req.LastName;
        artist.Email = req.Email;
        artist.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(req.Slug))
        {
            string slug = SlugHelper.GenerateSlug(req.Slug);
            // IgnoreQueryFilters: slug must be globally unique for public portfolio URLs
            bool taken = await db.Artists
                .IgnoreQueryFilters()
                .AnyAsync(a => a.Slug == slug && a.Id != command.Id && a.DeletedAt == null, ct);
            if (taken)
                throw new BusinessRuleViolationException($"The slug '{slug}' is already in use.");
            artist.SetSlug(slug);
        }

        await db.SaveChangesAsync(ct);

        return ArtistMapping.Map(artist);
    }
}
