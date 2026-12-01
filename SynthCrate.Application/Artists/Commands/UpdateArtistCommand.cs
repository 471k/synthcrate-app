using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Artists;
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
            db.Artists, command.Id, currentUser, ct);
        // A suspended creator can't edit their profile (Decisions Log 2026-11-27, CP7); an admin acting on it can.
        CatalogOwnershipGuard.EnsureNotSuspended(artist, currentUser);

        bool emailTaken = await db.Artists.AnyAsync(a => a.Email == req.Email && a.Id != command.Id, ct);
        if (emailTaken)
            throw new BusinessRuleViolationException($"An artist with email '{req.Email}' already exists.");

        artist.FirstName = req.FirstName;
        artist.LastName = req.LastName;
        artist.Email = req.Email;
        artist.Bio = NormalizeBio(req.Bio);
        artist.UpdatedAt = DateTime.UtcNow;

        string? slug = null;
        if (!string.IsNullOrWhiteSpace(req.Slug))
        {
            slug = SlugHelper.GenerateSlug(req.Slug);
            // IgnoreQueryFilters: slug must be globally unique for public portfolio URLs, and a soft-deleted
            // profile's slug stays reserved (ArtistSlugHelper), so the soft-delete filter must not hide it.
            bool taken = await db.Artists
                .IgnoreQueryFilters()
                .AnyAsync(a => a.Slug == slug && a.Id != command.Id, ct);
            if (taken)
                throw new BusinessRuleViolationException(ArtistSlugHelper.SlugTakenMessage(slug));
            // Risk-areas P6.1: the old public URL keeps working as a 301 to the new one. A row left by an earlier
            // holder of the same slug is pointed at this creator, its latest holder.
            if (artist.Slug is not null && artist.Slug != slug)
            {
                string oldSlug = artist.Slug;
                SlugRedirect? existing = await db.SlugRedirects
                    .FirstOrDefaultAsync(r => r.TargetType == SeoTargetType.Creator && r.OldSlug == oldSlug, ct);
                if (existing is null)
                    db.SlugRedirects.Add(new SlugRedirect(SeoTargetType.Creator, oldSlug, artist.Id, artist.UpdatedAt));
                else if (existing.TargetId != artist.Id)
                    existing.Retarget(artist.Id, artist.UpdatedAt);
            }
            artist.SetSlug(slug);
        }

        // Risk-areas P5.1: a rename is screened against the protected names (a flag for admins, never a block).
        await SynthCrate.Application.Moderation.ProtectedNameScreen.ScreenCreatorAsync(db, artist, artist.UpdatedAt, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (slug is not null && DuplicateKeyViolation.IsOn(ex, ArtistSlugHelper.SlugIndexName))
        {
            // Another save took the slug between the check above and this write: the unique index caught it.
            throw new BusinessRuleViolationException(ArtistSlugHelper.SlugTakenMessage(slug));
        }

        return ArtistMapping.Map(artist);
    }

    /// <summary>Blank becomes null; line breaks are stored as <c>\n</c>; outer whitespace is trimmed (D16 P2).</summary>
    internal static string? NormalizeBio(string? bio) =>
        string.IsNullOrWhiteSpace(bio) ? null : bio.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
}
