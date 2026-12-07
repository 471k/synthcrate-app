using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Seo;

/// <summary>SEO rules (configuration section <c>Seo</c>, risk-areas P6). Placeholders, flagged in the run report.</summary>
public class SeoOptions
{
    public const string SectionName = "Seo";

    /// <summary>Creator, genre and chart pages with fewer visible items are noindex,follow and left out of the sitemap.</summary>
    public int MinVisibleItemsToIndex { get; set; } = 3;

    /// <summary>Below Google's 50,000, with margin for the 50 MB limit.</summary>
    public int SitemapShardMaxUrls { get; set; } = 45_000;

    /// <summary>Uncompressed bytes per shard; a shard splits on whichever limit is hit first.</summary>
    public int SitemapShardMaxBytes { get; set; } = 45 * 1024 * 1024;

    public int PayloadCacheSeconds { get; set; } = 600;
}

/// <summary>The public page kinds that have an SEO payload. Playlists don't exist yet.</summary>
public enum SeoPageType
{
    Track,
    Release,
    Creator,
    Genre,
    Chart,
}

/// <summary>Public paths for each page kind. Public creator pages stay at /artist/:slug (/creator/* is the private app).</summary>
public static class SeoPaths
{
    public static string Track(string slug) => $"/track/{slug}";
    public static string Release(string slug) => $"/release/{slug}";
    public static string Creator(string slug) => $"/artist/{slug}";
    public static string Genre(string slug) => $"/genre/{slug}";
    public static string Chart(string slug) => $"/charts/{slug}";

    public static string For(SeoPageType type, string slug) => type switch
    {
        SeoPageType.Track => Track(slug),
        SeoPageType.Release => Release(slug),
        SeoPageType.Creator => Creator(slug),
        SeoPageType.Genre => Genre(slug),
        _ => Chart(slug),
    };

    public static bool TryParse(string value, out SeoPageType type)
    {
        type = value.ToLowerInvariant() switch
        {
            "track" => SeoPageType.Track,
            "release" => SeoPageType.Release,
            "creator" or "artist" => SeoPageType.Creator,
            "genre" => SeoPageType.Genre,
            "chart" or "charts" => SeoPageType.Chart,
            _ => (SeoPageType)(-1),
        };
        return Enum.IsDefined(type);
    }
}

/// <summary>
/// Builds the SEO payload for a public page (risk-areas P6.2), always through the visibility rule:
/// - visible: the payload (cached in Redis for <c>Seo:PayloadCacheSeconds</c>; takedowns remove the key, P5.4);
/// - an old slug with a redirect: 301 to the current page (<see cref="MovedPermanentlyException"/>);
/// - taken down (the track or its release): 410 (<see cref="GoneException"/>, D11b);
/// - anything else not visible: 404.
/// Titles and descriptions come from the templates recorded in docs/claude/seo.md. The thin-page guard marks creator,
/// genre and chart pages with fewer than <c>Seo:MinVisibleItemsToIndex</c> visible items noindex,follow.
/// </summary>
public class SeoPayloadBuilder(IAppDbContext db, IAppSettings settings, ICatalogCache cache, IOptions<SeoOptions> options, IR2Service r2)
{
    public const string Index = "index,follow";
    public const string NoIndex = "noindex,follow";
    public const string SiteName = "SynthCrate";
    private const int MaxDescription = 160;
    private const int ListLimit = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string Base => settings.BaseUrl.TrimEnd('/');
    private string Abs(string path) => Base + path;
    private string DefaultImage => Abs("/og-image.png");

    /// <summary>The site image og:image falls back to when a page has no image of its own.</summary>
    public string DefaultImageUrl => DefaultImage;

    public static string CacheKey(SeoPageType type, string slug) => type switch
    {
        SeoPageType.Track => CatalogCacheKeys.SeoTrack(slug),
        SeoPageType.Release => CatalogCacheKeys.SeoRelease(slug),
        SeoPageType.Creator => CatalogCacheKeys.SeoCreator(slug),
        SeoPageType.Genre => CatalogCacheKeys.SeoGenre(slug),
        _ => CatalogCacheKeys.SeoChart(slug),
    };

    public async Task<SeoPayloadResponse> BuildAsync(SeoPageType type, string slug, CancellationToken ct)
    {
        string key = CacheKey(type, slug);
        string? cached = await cache.GetAsync(key, ct);
        if (!string.IsNullOrEmpty(cached)) return JsonSerializer.Deserialize<SeoPayloadResponse>(cached, Json)!;

        SeoPayloadResponse payload = type switch
        {
            SeoPageType.Track => await TrackAsync(slug, ct),
            SeoPageType.Release => await ReleaseAsync(slug, ct),
            SeoPageType.Creator => await CreatorAsync(slug, ct),
            SeoPageType.Genre => await GenreAsync(slug, ct),
            _ => await ChartAsync(slug, ct),
        };
        await cache.SetAsync(key, JsonSerializer.Serialize(payload, Json), TimeSpan.FromSeconds(options.Value.PayloadCacheSeconds), ct);
        return payload;
    }

    private async Task<SeoPayloadResponse> TrackAsync(string slug, CancellationToken ct)
    {
        Track? t = await db.Tracks.AsNoTracking().WherePubliclyVisible()
            .Include(x => x.Artist).Include(x => x.Release).Include(x => x.Provenance!).ThenInclude(p => p.Generator)
            .FirstOrDefaultAsync(x => x.Slug == slug, ct);
        if (t is null)
        {
            await RedirectOrThrowAsync(SeoTargetType.Track, slug, ct);
            // D19 DL5: a track its creator deleted answers 410, so search engines drop it. IgnoreQueryFilters: approved
            // usage (architecture.md); only the deleted flag is read.
            if (await db.Tracks.IgnoreQueryFilters().AnyAsync(x => x.Slug == slug && x.DeletedAt != null, ct))
                throw new GoneException(CatalogDeleteMessages.TrackGone);
            bool takenDown = await db.Tracks.AsNoTracking().AnyAsync(x => x.Slug == slug
                && (x.Status == TrackStatus.TakenDown || x.Release.Status == ReleaseStatus.TakenDown), ct);
            if (takenDown) throw new GoneException(GetPublicTrackHandler.TakenDownMessage);
            throw new NotFoundException(nameof(Track), slug);
        }

        string creator = PublicTrackMapping.CreatorName(t.Artist);
        string? genre = t.GenreId is Guid gid ? await db.Genres.AsNoTracking().Where(g => g.Id == gid).Select(g => g.Name).FirstOrDefaultAsync(ct) : null;
        string? provenance = t.Provenance is null ? null : ProvenanceText.Summary(t.Provenance, t.Provenance.Generator?.Name ?? string.Empty);
        string url = Abs(SeoPaths.Track(t.Slug));
        string? creatorUrl = t.Artist.Slug is null ? null : Abs(SeoPaths.Creator(t.Artist.Slug));
        bool releaseVisible = t.Release.Status == ReleaseStatus.Published;
        // D18 CV6: a track shows its release's cover, never a hidden release's.
        string? image = releaseVisible ? ReleaseCoverUrls.Of(r2, t.Release.CoverObjectKey) : null;
        string title = $"{t.Title} by {creator} | {SiteName}";
        string description = Clip($"Listen to {t.Title} by {creator}{(genre is null ? "" : $", {genre}")} on {SiteName}. {provenance}");

        JsonObject doc = JsonLd.Graph(
            JsonLd.MusicRecording(t.Title, url, JsonLd.ArtistRef(creator, creatorUrl),
                releaseVisible ? new JsonObject { ["@type"] = "MusicAlbum", ["name"] = t.Release.Title, ["url"] = Abs(SeoPaths.Release(t.Release.Slug)) } : null,
                t.DurationMs, genre, t.PublishedAt, image, provenance),
            JsonLd.Breadcrumbs((SiteName, Abs("/")), (creator, creatorUrl ?? url), (t.Title, url)));
        List<SeoLinkResponse> links = [];
        if (creatorUrl is not null) links.Add(new SeoLinkResponse(creator, creatorUrl));
        if (releaseVisible) links.Add(new SeoLinkResponse(t.Release.Title, Abs(SeoPaths.Release(t.Release.Slug))));
        return Payload(title, description, url, Index, "music.song", image, doc, t.Title, links);
    }

    private async Task<SeoPayloadResponse> ReleaseAsync(string slug, CancellationToken ct)
    {
        Release? r = await db.Releases.AsNoTracking().WherePubliclyVisible().Include(x => x.Artist).FirstOrDefaultAsync(x => x.Slug == slug, ct);
        if (r is null)
        {
            await RedirectOrThrowAsync(SeoTargetType.Release, slug, ct);
            // D19 DL5 (IgnoreQueryFilters: approved usage).
            if (await db.Releases.IgnoreQueryFilters().AnyAsync(x => x.Slug == slug && x.DeletedAt != null, ct))
                throw new GoneException(CatalogDeleteMessages.ReleaseGone);
            if (await db.Releases.AsNoTracking().AnyAsync(x => x.Slug == slug && x.Status == ReleaseStatus.TakenDown, ct))
                throw new GoneException(GetPublicTrackHandler.TakenDownMessage);
            throw new NotFoundException(nameof(Release), slug);
        }

        var tracks = await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.ReleaseId == r.Id)
            .OrderBy(t => t.CreatedAt).Select(t => new { t.Title, t.Slug }).ToListAsync(ct);
        string creator = PublicTrackMapping.CreatorName(r.Artist);
        string url = Abs(SeoPaths.Release(r.Slug));
        string? creatorUrl = r.Artist.Slug is null ? null : Abs(SeoPaths.Creator(r.Artist.Slug));
        List<(string Name, string Url)> items = tracks.Select(t => (t.Title, Abs(SeoPaths.Track(t.Slug)))).ToList();
        string? image = ReleaseCoverUrls.Of(r2, r.CoverObjectKey); // D18 CV6: the release passed the visibility rule
        string title = $"{r.Title} by {creator} | {SiteName}";
        string description = Clip($"{r.Title}, a release by {creator} on {SiteName}: {items.Count} track{(items.Count == 1 ? "" : "s")}.");
        JsonObject doc = JsonLd.Graph(
            JsonLd.MusicAlbum(r.Title, url, JsonLd.ArtistRef(creator, creatorUrl), items, r.PublishedAt, image),
            JsonLd.Breadcrumbs((SiteName, Abs("/")), (creator, creatorUrl ?? url), (r.Title, url)));
        List<SeoLinkResponse> links = items.Select(i => new SeoLinkResponse(i.Name, i.Url)).ToList();
        if (creatorUrl is not null) links.Insert(0, new SeoLinkResponse(creator, creatorUrl));
        return Payload(title, description, url, Index, "music.album", image, doc, r.Title, links);
    }

    private async Task<SeoPayloadResponse> CreatorAsync(string slug, CancellationToken ct)
    {
        Artist? a = await db.Artists.AsNoTracking().WherePubliclyVisible().FirstOrDefaultAsync(x => x.Slug == slug, ct);
        if (a is null)
        {
            await RedirectOrThrowAsync(SeoTargetType.Creator, slug, ct);
            throw new NotFoundException(nameof(Artist), slug);
        }

        var tracks = await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.ArtistId == a.Id)
            .OrderByDescending(t => t.PublishedAt).Take(ListLimit).Select(t => new { t.Title, t.Slug }).ToListAsync(ct);
        string name = PublicTrackMapping.CreatorName(a);
        string url = Abs(SeoPaths.Creator(slug));
        List<(string Name, string Url)> items = tracks.Select(t => (t.Title, Abs(SeoPaths.Track(t.Slug)))).ToList();
        string title = $"{name}: AI music on {SiteName}";
        string description = Clip(string.IsNullOrWhiteSpace(a.Bio)
            ? $"{name} on {SiteName}: {items.Count} track{(items.Count == 1 ? "" : "s")} made with AI."
            : a.Bio!);
        string robots = items.Count >= options.Value.MinVisibleItemsToIndex ? Index : NoIndex;
        // D16 P3: the profile photo is the creator's JSON-LD image and og:image (the default image when unset).
        string? image = string.IsNullOrWhiteSpace(a.ProfileImageUrl) ? null : a.ProfileImageUrl;
        JsonObject doc = JsonLd.Graph(
            JsonLd.MusicGroup(name, url, string.IsNullOrWhiteSpace(a.Bio) ? null : a.Bio, image, items),
            JsonLd.Breadcrumbs((SiteName, Abs("/")), (name, url)));
        return Payload(title, description, url, robots, "profile", image, doc, name, items.Select(i => new SeoLinkResponse(i.Name, i.Url)).ToList());
    }

    private async Task<SeoPayloadResponse> GenreAsync(string slug, CancellationToken ct)
    {
        Genre? found = await db.Genres.AsNoTracking().FirstOrDefaultAsync(g => g.Slug == slug, ct);
        // D50 GS5: a sub-genre has no page of its own, for a crawler as for the API.
        Genre genre = found is { IsFamily: true } ? found : throw new NotFoundException(nameof(Genre), slug);
        var tracks = await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.GenreId == genre.Id)
            .OrderByDescending(t => t.PublishedAt).Take(ListLimit).Select(t => new { t.Title, t.Slug }).ToListAsync(ct);
        string url = Abs(SeoPaths.Genre(slug));
        List<(string Name, string Url)> items = tracks.Select(t => (t.Title, Abs(SeoPaths.Track(t.Slug)))).ToList();
        string title = $"{genre.Name} AI music | {SiteName}";
        string description = Clip($"The latest {genre.Name} tracks made with AI on {SiteName}.");
        string robots = items.Count >= options.Value.MinVisibleItemsToIndex ? Index : NoIndex;
        JsonObject doc = JsonLd.Graph(
            JsonLd.ItemList(items, $"{genre.Name} on {SiteName}"),
            JsonLd.Breadcrumbs((SiteName, Abs("/")), (genre.Name, url)));
        return Payload(title, description, url, robots, "website", null, doc, genre.Name, items.Select(i => new SeoLinkResponse(i.Name, i.Url)).ToList());
    }

    private async Task<SeoPayloadResponse> ChartAsync(string slug, CancellationToken ct)
    {
        (ChartType type, string label) = slug switch
        {
            "top-100" => (ChartType.OverallTop100, "Top 100"),
            "hype" => (ChartType.Hype, "Hype"),
            "staff-picks" => (ChartType.StaffPicks, "Staff picks"),
            _ => throw new NotFoundException("Chart", slug),
        };
        ChartResponse chart = await new GetChartHandler(db, r2).Handle(new GetChartQuery(type, null, null, 100), ct);
        string url = Abs(SeoPaths.Chart(slug));
        List<(string Name, string Url)> items = chart.Entries.Select(e => (e.Track.Title, Abs(SeoPaths.Track(e.Track.Slug)))).ToList();
        string title = $"{label} chart: AI music | {SiteName}";
        string description = Clip(type == ChartType.StaffPicks
            ? $"AI-made tracks chosen by the {SiteName} team."
            : $"This week's {label} on {SiteName}: the AI-made tracks the most different listeners played.");
        string robots = items.Count >= options.Value.MinVisibleItemsToIndex ? Index : NoIndex;
        JsonObject doc = JsonLd.Graph(
            JsonLd.ItemList(items, $"{label} on {SiteName}"),
            JsonLd.Breadcrumbs((SiteName, Abs("/")), ("Charts", Abs(SeoPaths.Chart("top-100"))), (label, url)));
        return Payload(title, description, url, robots, "website", null, doc, label, items.Select(i => new SeoLinkResponse(i.Name, i.Url)).ToList());
    }

    private async Task RedirectOrThrowAsync(SeoTargetType type, string oldSlug, CancellationToken ct)
    {
        Guid? targetId = await db.SlugRedirects.AsNoTracking().Where(r => r.TargetType == type && r.OldSlug == oldSlug)
            .Select(r => (Guid?)r.TargetId).FirstOrDefaultAsync(ct);
        if (targetId is null) return;
        string? current = type switch
        {
            SeoTargetType.Track => await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.Id == targetId).Select(t => t.Slug).FirstOrDefaultAsync(ct),
            SeoTargetType.Release => await db.Releases.AsNoTracking().WherePubliclyVisible().Where(r => r.Id == targetId).Select(r => r.Slug).FirstOrDefaultAsync(ct),
            _ => await db.Artists.AsNoTracking().WherePubliclyVisible().Where(a => a.Id == targetId).Select(a => a.Slug).FirstOrDefaultAsync(ct),
        };
        if (current is not null && current != oldSlug)
            throw new MovedPermanentlyException(type switch
            {
                SeoTargetType.Track => SeoPaths.Track(current),
                SeoTargetType.Release => SeoPaths.Release(current),
                _ => SeoPaths.Creator(current),
            });
    }

    private SeoPayloadResponse Payload(string title, string description, string canonical, string robots, string ogType, string? image,
        JsonObject jsonLd, string heading, List<SeoLinkResponse> links) =>
        new(title, description, canonical, robots,
            new SeoOpenGraphResponse(ogType, title, description, canonical, image ?? DefaultImage, Audio: null),
            JsonLd.Serialize(jsonLd), heading, links);

    private static string Clip(string text)
    {
        string t = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= MaxDescription ? t : t[..(MaxDescription - 1)].TrimEnd() + "…";
    }
}
