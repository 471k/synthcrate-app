using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Moderation;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Seo;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Catalog;

/// <summary>The cached public pages one change touches, and the tracks behind them.</summary>
public sealed record AffectedCatalogPages(List<string> CacheKeys, List<Guid> TrackIds);

/// <summary>
/// What happens after a change to what the public can see (risk-areas P5.4, shared with the delete flow in D19 DL6):
/// remove the cached catalog, SEO and embed payloads of every affected page, enqueue the chart rebuild for every
/// affected track and the sitemap shard regeneration for the affected types (P6.5), and the preview sync of every affected
/// track (PD147). The read paths also apply the
/// visibility rule, so nothing depends on these running first.
///
/// <see cref="CollectAsync"/> reads the affected pages through the soft-delete filter, so a caller that hides rows by
/// deleting them collects BEFORE saving and applies after; a takedown or restore can collect after saving.
/// </summary>
public class CatalogChangeEffects(IAppDbContext db, IJobScheduler jobs, ICatalogCache cache)
{
    public async Task PropagateAsync(ModerationTargetType type, Guid targetId, CancellationToken ct)
    {
        AffectedCatalogPages pages = await CollectAsync(type, targetId, ct);
        await ApplyAsync(pages, SitemapTypesFor(type), ct);
    }

    public async Task<AffectedCatalogPages> CollectAsync(ModerationTargetType type, Guid targetId, CancellationToken ct)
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

    public async Task ApplyAsync(AffectedCatalogPages pages, string[] sitemapTypes, CancellationToken ct)
    {
        await cache.RemoveAsync(pages.CacheKeys, ct);
        foreach (Guid id in pages.TrackIds) jobs.EnqueueChartRebuildForTrack(id);
        jobs.EnqueueSitemapRegeneration(sitemapTypes);
        // PD147: a hidden, taken-down or deleted track loses its preview object; a restored one gets a new one.
        if (pages.TrackIds.Count > 0) jobs.EnqueuePreviewSync(pages.TrackIds.ToArray());
    }

    /// <summary>
    /// A release's cover changed (D18 CV7): its page, its tracks' pages and embeds, its creator's page, its tracks'
    /// genre pages and the chart pages are dropped from the cache. No chart rebuild (what's eligible didn't change) and
    /// no sitemap regeneration (the sitemaps carry no image entries).
    /// </summary>
    public async Task InvalidateReleaseCoverAsync(Guid releaseId, CancellationToken ct)
    {
        AffectedCatalogPages pages = await CollectAsync(ModerationTargetType.Release, releaseId, ct);
        await cache.RemoveAsync(pages.CacheKeys, ct);
    }

    /// <summary>A track or release change touches every shard but the static pages; a creator change touches all.</summary>
    public static string[] SitemapTypesFor(ModerationTargetType type) => type switch
    {
        ModerationTargetType.Track or ModerationTargetType.Release =>
            [SitemapTypes.Tracks, SitemapTypes.Releases, SitemapTypes.Creators, SitemapTypes.Genres, SitemapTypes.Charts],
        _ => SitemapTypes.All,
    };
}
