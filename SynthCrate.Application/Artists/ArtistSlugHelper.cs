using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Utilities;

namespace SynthCrate.Application.Artists;

/// <summary>
/// Artist-slug uniqueness loop, used by creator sign-up (RegisterCreatorHandler). The template's two studio-side
/// creation paths (CreateArtistHandler, AcceptStudioJoinInviteHandler) went with the studios.
/// </summary>
public static class ArtistSlugHelper
{
    public static async Task<string> GenerateUniqueSlugAsync(
        IAppDbContext db, string firstName, string lastName, CancellationToken ct)
    {
        string baseSlug = SlugHelper.GenerateSlug($"{firstName} {lastName}");
        string slug = baseSlug;
        int counter = 2;
        // IgnoreQueryFilters: slug must be globally unique for public portfolio URLs
        while (await db.Artists.IgnoreQueryFilters().AnyAsync(a => a.Slug == slug && a.DeletedAt == null, ct))
        {
            slug = $"{baseSlug}-{counter}";
            counter++;
        }

        return slug;
    }
}
