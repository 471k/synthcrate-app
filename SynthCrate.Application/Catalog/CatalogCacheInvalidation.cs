using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Moderation;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Catalog;

/// <summary>The cached public pages one change touches, and the tracks behind them.</summary>
public sealed record AffectedCatalogPages(List<string> CacheKeys, List<Guid> TrackIds);

/// <summary>
/// Which cached catalog, SEO and embed payloads a change to a track, release or creator profile touches (extracted from
/// moderation's takedown propagation in D18 CV7, so a cover change and a takedown invalidate exactly the same pages).
/// Callers remove the keys and add their own side effects (moderation also rebuilds charts and sitemaps).
/// </summary>
public static class CatalogCacheInvalidation
{
    public static async Task<AffectedCatalogPages> CollectAsync(
        IAppDbContext db, ModerationTargetType type, Guid targetId, CancellationToken ct)
    {
        List<(Guid Id, string Slug)> tracks = await ModerationTargets.AffectedTracksAsync(db, type, targetId, ct);
        List<string> keys = tracks.SelectMany(t => CatalogCacheKeys.ForTrack(t.Slug)).ToList();
        List<Guid> trackIds = tracks.Select(t => t.Id).ToList();

        // The release and creator pages list their tracks (titles and links in the payload and its JSON-LD), so every
        // affected track's release and creator page goes too, whatever the target type.
        HashSet<Guid> releaseIds = (await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id))
            .Select(t => t.ReleaseId).Distinct().ToListAsync(ct)).ToHashSet();
        HashSet<Guid> artistIds = (await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id))
            .Select(t => t.ArtistId).Distinct().ToListAsync(ct)).ToHashSet();
        if (type == ModerationTargetType.Release)
        {
            releaseIds.Add(targetId);
            Guid? artistId = await db.Releases.AsNoTracking().Where(r => r.Id == targetId).Select(r => (Guid?)r.ArtistId).FirstOrDefaultAsync(ct);
            if (artistId is Guid releaseArtist) artistIds.Add(releaseArtist);
        }
        else if (type == ModerationTargetType.CreatorProfile)
        {
            artistIds.Add(targetId);
            List<Guid> creatorReleases = await db.Releases.AsNoTracking().Where(r => r.ArtistId == targetId).Select(r => r.Id).ToListAsync(ct);
            releaseIds.UnionWith(creatorReleases);
        }

        List<string> releaseSlugs = await db.Releases.AsNoTracking().Where(r => releaseIds.Contains(r.Id)).Select(r => r.Slug).ToListAsync(ct);
        keys.AddRange(releaseSlugs.SelectMany(CatalogCacheKeys.ForRelease));
        List<string?> creatorSlugs = await db.Artists.AsNoTracking().Where(a => artistIds.Contains(a.Id)).Select(a => a.Slug).ToListAsync(ct);
        keys.AddRange(creatorSlugs.OfType<string>().SelectMany(CatalogCacheKeys.ForCreator));

        List<string> genreSlugs = await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id) && t.GenreId != null)
            .Join(db.Genres, t => t.GenreId, g => g.Id, (t, g) => g.Slug).Distinct().ToListAsync(ct);
        keys.AddRange(genreSlugs.Select(CatalogCacheKeys.SeoGenre));
        keys.AddRange(CatalogCacheKeys.ForCharts());

        return new AffectedCatalogPages(keys, trackIds);
    }

    /// <summary>
    /// A release's cover changed (CV7): its page, its tracks' pages and embeds, its creator's page, its tracks' genre
    /// pages and the chart pages are dropped from the cache. No chart rebuild (what's eligible didn't change) and no
    /// sitemap regeneration (the sitemaps carry no image entries).
    /// </summary>
    public static async Task ForReleaseAsync(IAppDbContext db, ICatalogCache cache, Guid releaseId, CancellationToken ct)
    {
        AffectedCatalogPages pages = await CollectAsync(db, ModerationTargetType.Release, releaseId, ct);
        await cache.RemoveAsync(pages.CacheKeys, ct);
    }
}
