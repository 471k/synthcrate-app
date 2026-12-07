using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Application.Catalog.Genres;

/// <summary>
/// The genre rules a track write goes through (D50). GS1: the genre is a family, the sub-genre one of that family's.
/// GS7: an inactive genre or sub-genre is accepted only when it is the track's current value (kept, not chosen).
/// GS7b (PD107): once a track has been published, only an admin changes a genre or sub-genre it already has; its
/// creator may still fill an empty one. PD110 (D51, AC2): nobody removes a published track's genre, an admin included:
/// an admin changes it to another one. Removing the sub-genre stays allowed for admins.
/// </summary>
public static class TrackGenreRules
{
    public const string ChangeAfterPublishMessage = "To change the genre of a published track, contact us.";
    public const string PublishedKeepsGenreMessage = "A published track keeps a genre: choose another one.";
    public const string UnknownGenreMessage = "Choose a genre from the list.";
    public const string UnknownSubGenreMessage = "Choose a sub-genre of the chosen genre.";
    public const string SubGenreNeedsGenreMessage = "Choose a genre before a sub-genre.";
    public const string InactiveGenreMessage = "That genre is no longer offered. Choose another one.";
    public const string InactiveSubGenreMessage = "That sub-genre is no longer offered. Choose another one.";

    /// <summary>
    /// Refuses (422) a genre choice that breaks GS1 or GS7. <paramref name="currentGenreId"/> and
    /// <paramref name="currentSubGenreId"/> are the track's values before the write, null for a new track. A pair that
    /// repeats the current values is kept as it is.
    /// </summary>
    public static async Task EnsureValidChoiceAsync(
        IAppDbContext db, Guid? genreId, Guid? subGenreId, Guid? currentGenreId, Guid? currentSubGenreId, CancellationToken ct)
    {
        if (genreId == currentGenreId && subGenreId == currentSubGenreId) return;
        if (genreId is null)
        {
            if (subGenreId is not null) throw new BusinessRuleViolationException(SubGenreNeedsGenreMessage);
            return;
        }

        List<Genre> rows = await db.Genres.AsNoTracking().Where(g => g.Id == genreId || g.Id == subGenreId).ToListAsync(ct);
        Genre? family = rows.FirstOrDefault(g => g.Id == genreId);
        if (family is null || !family.IsFamily) throw new BusinessRuleViolationException(UnknownGenreMessage);
        if (!family.IsActive && genreId != currentGenreId) throw new BusinessRuleViolationException(InactiveGenreMessage);

        if (subGenreId is null) return;
        Genre? sub = rows.FirstOrDefault(g => g.Id == subGenreId);
        if (sub is null || sub.ParentGenreId != family.Id) throw new BusinessRuleViolationException(UnknownSubGenreMessage);
        if (!sub.IsActive && subGenreId != currentSubGenreId) throw new BusinessRuleViolationException(InactiveSubGenreMessage);
    }

    /// <summary>
    /// GS7b: refuses (422) a non-admin's change to a genre or sub-genre a published track already has. Filling an empty
    /// one is allowed, and so is every change before the first publish.
    /// PD110 (AC2): refuses (422) an admin's write that removes the genre a published track has. A published track that
    /// never had a genre (published before D50) has none to keep, so an admin's edit that leaves it empty goes through.
    /// </summary>
    public static void EnsureAllowedAfterPublish(Track track, Guid? genreId, Guid? subGenreId, bool isAdmin)
    {
        if (track.PublishedAt is null) return;
        if (isAdmin)
        {
            if (track.GenreId is not null && genreId is null) throw new BusinessRuleViolationException(PublishedKeepsGenreMessage);
            return;
        }
        bool changesGenre = track.GenreId is not null && genreId != track.GenreId;
        bool changesSubGenre = track.SubGenreId is not null && subGenreId != track.SubGenreId;
        if (changesGenre || changesSubGenre) throw new BusinessRuleViolationException(ChangeAfterPublishMessage);
    }
}
