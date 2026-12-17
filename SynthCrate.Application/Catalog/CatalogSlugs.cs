using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog;

/// <summary>
/// Unique slugs for new tracks and releases (risk-areas P6.1 rule: collisions append <c>-{shortId}</c>). A slug is
/// unique across every row, soft-deleted ones included, so a deleted page's address is never reused for another;
/// the unique indexes enforce the same rule in the database. IgnoreQueryFilters: approved usage (architecture.md).
/// Slugs are set once at creation and are not regenerated when a title changes (P6.1).
/// </summary>
public static class CatalogSlugs
{
    public static async Task<string> ForNewTrackAsync(IAppDbContext db, string title, Guid trackId, CancellationToken ct)
    {
        string slug = SlugGenerator.Generate(title);
        bool taken = slug.Length == 0 || await db.Tracks.IgnoreQueryFilters().AnyAsync(t => t.Slug == slug, ct);
        return taken ? SlugGenerator.WithShortId(slug, trackId) : slug;
    }

    public static async Task<string> ForNewReleaseAsync(IAppDbContext db, string title, Guid releaseId, CancellationToken ct)
    {
        string slug = SlugGenerator.Generate(title);
        bool taken = slug.Length == 0 || await db.Releases.IgnoreQueryFilters().AnyAsync(r => r.Slug == slug, ct);
        return taken ? SlugGenerator.WithShortId(slug, releaseId) : slug;
    }
}

/// <summary>Owner-facing projections of catalog rows.</summary>
public static class CreatorCatalogMapping
{
    /// <summary>The owner's view of a release; the cover URL comes from its stored key (D18 CV1).</summary>
    public static CreatorReleaseResponse Map(Release r, IR2Service r2) => Map(r, ReleaseCoverUrls.Of(r2, r.CoverObjectKey));

    public static CreatorReleaseResponse Map(Release r, string? coverUrl) =>
        new(r.Id, r.Title, r.Slug, r.Status.ToString(), r.PublishedAt, r.CreatedAt, r.UpdatedAt, CoverUrl: coverUrl);

    /// <summary>
    /// The owner's view of a track. <c>LockedByModeration</c> (PD75): the track or its release is taken down, so the
    /// owner can't change it; it reads the release when it's loaded (every read that maps a track loads it).
    /// </summary>
    public static CreatorTrackResponse Map(Track t) =>
        new(t.Id, t.ReleaseId, t.Title, t.Slug, t.Status.ToString(), t.GenreId, t.PublishedAt, t.CreatedAt, t.UpdatedAt,
            t.OriginalBytes, t.OriginalContentType, t.FailureReason, t.InspectionPending, t.PublishBlockedReason,
            LockedByModeration: t.Status == TrackStatus.TakenDown || t.Release?.Status == ReleaseStatus.TakenDown,
            SubGenreId: t.SubGenreId,
            HasPreview: t.HasPreview);
}
