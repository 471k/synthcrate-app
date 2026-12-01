using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Catalog;

/// <summary>
/// The single catalog visibility rule (instructions §9.4, risk-areas P1.3). Publicly visible means: the track is
/// <c>Published</c>, its release is <c>Published</c>, its creator is not suspended, and none of the three is
/// soft-deleted. Every public query composes these extensions; **no public query writes its own version.**
///
/// It never reads the account: a creator profile detached from a deleted account (<c>Artist.UserId</c> null,
/// <c>AccountDeletedAt</c> set) is exactly as visible as any other (instructions §7.4, P1.7).
///
/// Soft delete is also enforced by the global <c>DeletedAt</c> filter (Decisions Log 2026-11-27); the rule restates
/// it so the predicate stays correct for a query that had to call <c>IgnoreQueryFilters()</c>.
/// </summary>
public static class CatalogVisibility
{
    public static IQueryable<Track> WherePubliclyVisible(this IQueryable<Track> tracks) =>
        tracks.Where(t => t.Status == TrackStatus.Published
                       && t.DeletedAt == null
                       && t.Release.Status == ReleaseStatus.Published
                       && t.Release.DeletedAt == null
                       && t.Artist.SuspendedAt == null
                       && t.Artist.DeletedAt == null);

    /// <summary>A release page is public when the release is published and its creator is visible.</summary>
    public static IQueryable<Release> WherePubliclyVisible(this IQueryable<Release> releases) =>
        releases.Where(r => r.Status == ReleaseStatus.Published
                         && r.DeletedAt == null
                         && r.Artist.SuspendedAt == null
                         && r.Artist.DeletedAt == null);

    /// <summary>A creator page is public when the creator is neither suspended nor soft-deleted.</summary>
    public static IQueryable<Artist> WherePubliclyVisible(this IQueryable<Artist> artists) =>
        artists.Where(a => a.SuspendedAt == null && a.DeletedAt == null);

    /// <summary>The release rule for one loaded release and its creator (D18 CV6: a hidden release never shows its cover).</summary>
    public static bool IsPubliclyVisible(Release release, Artist artist) =>
        release.Status == ReleaseStatus.Published
        && release.DeletedAt == null
        && artist.SuspendedAt == null
        && artist.DeletedAt == null;

    /// <summary>The same rule for one loaded track (its <c>Release</c> and <c>Artist</c> must be loaded).</summary>
    public static bool IsPubliclyVisible(Track track) =>
        track.Status == TrackStatus.Published
        && track.DeletedAt == null
        && track.Release.Status == ReleaseStatus.Published
        && track.Release.DeletedAt == null
        && track.Artist.SuspendedAt == null
        && track.Artist.DeletedAt == null;
}
