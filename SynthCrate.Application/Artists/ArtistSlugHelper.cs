using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Utilities;

namespace SynthCrate.Application.Artists;

/// <summary>
/// Artist-slug uniqueness loop, used by creator sign-up (RegisterCreatorHandler). The template's two studio-side
/// creation paths (CreateArtistHandler, AcceptStudioJoinInviteHandler) went with the studios.
///
/// A slug is unique across every profile, soft-deleted ones included: a deleted profile keeps its address reserved
/// (Phi, 2026-11-27), and the unique index <see cref="SlugIndexName"/> enforces the same rule in the database. Both
/// writers (this loop's caller and UpdateArtistHandler) turn a duplicate-key failure on that index into
/// <see cref="SlugTakenMessage"/>, the error UpdateArtistHandler's pre-check returns.
/// </summary>
public static class ArtistSlugHelper
{
    /// <summary>The unique index on <c>artists.slug</c> (ArtistConfiguration).</summary>
    public const string SlugIndexName = "ix_artists_slug";

    public static string SlugTakenMessage(string slug) => $"The slug '{slug}' is already in use.";

    public static async Task<string> GenerateUniqueSlugAsync(
        IAppDbContext db, string firstName, string lastName, CancellationToken ct)
    {
        string baseSlug = SlugHelper.GenerateSlug($"{firstName} {lastName}");
        string slug = baseSlug;
        int counter = 2;
        // IgnoreQueryFilters: slug must be globally unique for public portfolio URLs, and a soft-deleted profile's
        // slug stays reserved, so the soft-delete filter must not hide it.
        while (await db.Artists.IgnoreQueryFilters().AnyAsync(a => a.Slug == slug, ct))
        {
            slug = $"{baseSlug}-{counter}";
            counter++;
        }

        return slug;
    }
}
