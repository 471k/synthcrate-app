using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Application.Social;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Seo;

// ── Payloads, crawler shell, embed ───────────────────────────────────────────

/// <summary>The SEO payload for a public page (risk-areas P6.2). Anonymous; 404, 410 or 301 per the visibility rule.</summary>
public record GetSeoPayloadQuery(string Type, string Slug) : IRequest<SeoPayloadResponse>;

public class GetSeoPayloadHandler(SeoPayloadBuilder builder) : IRequestHandler<GetSeoPayloadQuery, SeoPayloadResponse>
{
    public Task<SeoPayloadResponse> Handle(GetSeoPayloadQuery q, CancellationToken ct)
    {
        SeoPaths.TryParse(q.Type, out SeoPageType type);
        return builder.BuildAsync(type, q.Slug, ct);
    }
}

public class GetSeoPayloadValidator : AbstractValidator<GetSeoPayloadQuery>
{
    public GetSeoPayloadValidator()
    {
        RuleFor(x => x.Type).Must(t => SeoPaths.TryParse(t, out _)).WithMessage("Unknown page type.");
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
    }
}

/// <summary>The crawler shell HTML for a public page (risk-areas P6.4), rendered from the same payload.</summary>
public record GetSeoShellQuery(string Type, string Slug) : IRequest<string>;

public class GetSeoShellHandler(SeoPayloadBuilder builder) : IRequestHandler<GetSeoShellQuery, string>
{
    public async Task<string> Handle(GetSeoShellQuery q, CancellationToken ct)
    {
        SeoPaths.TryParse(q.Type, out SeoPageType type);
        return SeoShellRenderer.Render(await builder.BuildAsync(type, q.Slug, ct));
    }
}

public class GetSeoShellValidator : AbstractValidator<GetSeoShellQuery>
{
    public GetSeoShellValidator()
    {
        RuleFor(x => x.Type).Must(t => SeoPaths.TryParse(t, out _)).WithMessage("Unknown page type.");
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
    }
}

/// <summary>The embed shell for a track or release (risk-areas P6.6).</summary>
public record GetEmbedQuery(string Type, string Slug) : IRequest<string>;

public class GetEmbedHandler(SeoPayloadBuilder builder) : IRequestHandler<GetEmbedQuery, string>
{
    public async Task<string> Handle(GetEmbedQuery q, CancellationToken ct)
    {
        SeoPaths.TryParse(q.Type, out SeoPageType type);
        return EmbedRenderer.Render(await builder.BuildAsync(type, q.Slug, ct), builder.DefaultImageUrl);
    }
}

public class GetEmbedValidator : AbstractValidator<GetEmbedQuery>
{
    public GetEmbedValidator()
    {
        RuleFor(x => x.Type).Must(t => t is "track" or "release").WithMessage("Only tracks and releases can be embedded.");
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
    }
}

// ── Public release and genre pages ───────────────────────────────────────────

/// <summary>A public release page (risk-areas P6). Visibility rule; taken down is 410, other hidden 404, old slug 301.</summary>
public record GetPublicReleaseQuery(string Slug) : IRequest<PublicReleaseResponse>;

public class GetPublicReleaseHandler(IAppDbContext db, SeoPayloadBuilder seo, IR2Service r2) : IRequestHandler<GetPublicReleaseQuery, PublicReleaseResponse>
{
    public async Task<PublicReleaseResponse> Handle(GetPublicReleaseQuery q, CancellationToken ct)
    {
        Release? r = await db.Releases.AsNoTracking().WherePubliclyVisible().Include(x => x.Artist).FirstOrDefaultAsync(x => x.Slug == q.Slug, ct);
        if (r is null)
        {
            await seo.BuildAsync(SeoPageType.Release, q.Slug, ct); // throws the right 301/410/404
            throw new NotFoundException(nameof(Release), q.Slug);
        }
        List<Track> tracks = await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.ReleaseId == r.Id)
            .Include(t => t.Provenance!).ThenInclude(p => p.Generator).OrderBy(t => t.CreatedAt).ToListAsync(ct);
        return new PublicReleaseResponse(r.Id, r.Title, r.Slug, PublicTrackMapping.CreatorName(r.Artist), r.Artist.Slug, r.PublishedAt,
            tracks.Select(t => new PublicReleaseTrackResponse(t.Id, t.Title, t.Slug, t.DurationMs,
                t.Provenance is null ? null : ProvenanceText.GeneratorLabel(t.Provenance, t.Provenance.Generator?.Name ?? string.Empty),
                AiClassification: t.Provenance?.AiClassification?.ToString(), // PD100: the row tag, as ChartTracks.Map
                PartOrigins: ProvenanceOriginCode.Of(t.Provenance), // D58 (PD132): the row's five lines
                HasPreview: t.HasPreview)).ToList(), // D60 (PD149)
            ReleaseCoverUrls.Of(r2, r.CoverObjectKey)); // the release passed the visibility rule above (CV6)
    }
}

public class GetPublicReleaseValidator : AbstractValidator<GetPublicReleaseQuery>
{
    public GetPublicReleaseValidator() => RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
}

/// <summary>
/// A public genre page (risk-areas P6; D50 GS5): a family's 50 most recent publicly visible tracks, all of them or,
/// with <c>Sub</c> (a sub-genre slug), those of one of its sub-genres; and its sub-genres with their visible counts.
/// A sub-genre has no page of its own: its slug is 404. A <c>Sub</c> that isn't one of this family's is 422. A genre
/// that was switched off keeps its page and its tracks.
/// </summary>
public record GetPublicGenreQuery(string Slug, string? Sub = null) : IRequest<PublicGenreResponse>;

public class GetPublicGenreHandler(IAppDbContext db, IR2Service r2) : IRequestHandler<GetPublicGenreQuery, PublicGenreResponse>
{
    public const string NotThisGenresSubGenreMessage = "That sub-genre isn't part of this genre.";

    public async Task<PublicGenreResponse> Handle(GetPublicGenreQuery q, CancellationToken ct)
    {
        Genre? found = await db.Genres.AsNoTracking().FirstOrDefaultAsync(g => g.Slug == q.Slug, ct);
        Genre genre = found is { IsFamily: true } ? found : throw new NotFoundException(nameof(Genre), q.Slug);
        List<Genre> subGenres = await db.Genres.AsNoTracking().Where(g => g.ParentGenreId == genre.Id).ToListAsync(ct);

        IQueryable<Track> visible = db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.GenreId == genre.Id);
        IQueryable<Track> listed = visible;
        if (!string.IsNullOrWhiteSpace(q.Sub))
        {
            Genre sub = subGenres.FirstOrDefault(g => g.Slug == q.Sub) ?? throw new BusinessRuleViolationException(NotThisGenresSubGenreMessage);
            Guid subId = sub.Id;
            listed = visible.Where(t => t.SubGenreId == subId);
        }

        // The counts are the family's, whatever the filter, so the page's filter can show every option's count.
        Dictionary<Guid, int> counts = await GenreCounts.BySubGenreAsync(visible, ct);
        List<Track> tracks = await listed
            .Include(t => t.Artist).Include(t => t.Release).Include(t => t.Provenance!).ThenInclude(p => p.Generator)
            .OrderByDescending(t => t.PublishedAt).Take(50).ToListAsync(ct);
        // Every row is in this genre: its name comes from the row already loaded, no lookup query (D24 DP3).
        Dictionary<Guid, (string Name, string Slug)> genres = new() { [genre.Id] = (genre.Name, genre.Slug) };
        return new PublicGenreResponse(genre.Id, genre.Name, genre.Slug, tracks.Select(t => ChartTracks.Map(t, r2, genres)).ToList(),
            subGenres.Alphabetical().Select(s => new PublicSubGenreResponse(s.Name, s.Slug, counts.GetValueOrDefault(s.Id))).ToList());
    }
}

public class GetPublicGenreValidator : AbstractValidator<GetPublicGenreQuery>
{
    public GetPublicGenreValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Sub).MaximumLength(120);
    }
}

// ── Public creator page (UX3) ────────────────────────────────────────────────

/// <summary>
/// A public creator page (UX3): bio, photo, linked social accounts, visible tracks and releases. Visibility rule; a
/// suspended or soft-deleted creator is 404, an old slug 301. No portfolio, rating, review count or own-profile flag.
/// </summary>
public record GetPublicCreatorQuery(string Slug) : IRequest<PublicCreatorResponse>;

public class GetPublicCreatorHandler(IAppDbContext db, SeoPayloadBuilder seo, IR2Service r2) : IRequestHandler<GetPublicCreatorQuery, PublicCreatorResponse>
{
    public async Task<PublicCreatorResponse> Handle(GetPublicCreatorQuery q, CancellationToken ct)
    {
        Artist? a = await db.Artists.AsNoTracking().WherePubliclyVisible().FirstOrDefaultAsync(x => x.Slug == q.Slug, ct);
        if (a is null)
        {
            await seo.BuildAsync(SeoPageType.Creator, q.Slug, ct); // throws the right 301/404
            throw new NotFoundException(nameof(Artist), q.Slug);
        }
        List<Track> tracks = await db.Tracks.AsNoTracking().WherePubliclyVisible().Where(t => t.ArtistId == a.Id)
            .Include(t => t.Artist).Include(t => t.Release).Include(t => t.Provenance!).ThenInclude(p => p.Generator)
            .OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id).Take(50).ToListAsync(ct);
        // Releases with at least one visible track (the sitemap's rule), newest first, with that visible-track count.
        // The cover key is projected in the same query (no N+1) and mapped to a URL after it (CV6).
        var releaseRows = await db.Releases.AsNoTracking().WherePubliclyVisible().Where(r => r.ArtistId == a.Id)
            .Select(r => new { r.Id, r.Title, r.Slug, r.PublishedAt, r.CoverObjectKey, TrackCount = db.Tracks.WherePubliclyVisible().Count(t => t.ReleaseId == r.Id) })
            .Where(r => r.TrackCount > 0)
            .OrderByDescending(r => r.PublishedAt).ThenByDescending(r => r.Id)
            .ToListAsync(ct);
        List<PublicCreatorReleaseResponse> releases = releaseRows
            .Select(r => new PublicCreatorReleaseResponse(r.Id, r.Title, r.Slug, r.PublishedAt, r.TrackCount, ReleaseCoverUrls.Of(r2, r.CoverObjectKey)))
            .ToList();
        List<PublicSocialLinkResponse> socialLinks = await PublicSocialLinks.ForArtistAsync(db, a.Id, ct);
        // Distinct by track id (ui-reference §8: a benchmark listed one track twice).
        List<ChartTrackResponse> trackRows = await ChartTracks.MapAllAsync(db, r2, tracks.DistinctBy(t => t.Id).ToList(), ct);
        return new PublicCreatorResponse(a.Id, PublicTrackMapping.CreatorName(a), a.Slug!, a.Bio, a.ProfileImageUrl, a.HeaderImageUrl, socialLinks, trackRows, releases);
    }
}

public class GetPublicCreatorValidator : AbstractValidator<GetPublicCreatorQuery>
{
    public GetPublicCreatorValidator() => RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
}

// ── Catalog front page (UX2) ─────────────────────────────────────────────────

/// <summary>
/// Every publicly visible track, newest first, paged and filterable (UX2's home page list, extended by UX4 for
/// `/discover`). Filters: <c>Genre</c> (a genre slug; its tracks and its direct children's), <c>Generator</c> (an AI
/// generator slug, inactive ones included), <c>Vocals</c> (a <see cref="VocalsMode"/> name) and <c>Classification</c>
/// (D37 AI1: an <see cref="AiClassification"/> name, FullyAi or AiAssisted, the AS1 label as a filter facet). An unknown
/// genre or generator slug is 404; a track without provenance is left out whenever generator, vocals or classification
/// is set. <c>Sort</c>
/// (D24 DP4): <c>newest</c> (default, publish date descending), <c>oldest</c> (ascending) or <c>title</c> (A–Z), each
/// with the id as the tie-break, so paging is stable.
/// </summary>
/// <remarks>
/// D53 (L5, DX1): <c>Released</c> is <c>7d</c>, <c>30d</c> or <c>365d</c> and keeps the tracks published in that many
/// days up to now (UTC, the app's <see cref="TimeProvider"/>): <c>PublishedAt &gt;= now - period</c>.
/// </remarks>
public record GetPublicTrackListQuery(
    int Page, int PageSize, string? Genre, string? Generator, string? Vocals, string? Sort = null, string? Classification = null,
    string? Released = null)
    : IRequest<PublicTrackListResponse>;

public class GetPublicTrackListHandler(IAppDbContext db, IR2Service r2, TimeProvider clock) : IRequestHandler<GetPublicTrackListQuery, PublicTrackListResponse>
{
    public async Task<PublicTrackListResponse> Handle(GetPublicTrackListQuery q, CancellationToken ct)
    {
        IQueryable<Track> tracks = db.Tracks.AsNoTracking().WherePubliclyVisible();

        if (!string.IsNullOrWhiteSpace(q.Genre))
        {
            Guid genreId = await db.Genres.AsNoTracking().Where(g => g.Slug == q.Genre).Select(g => g.Id).FirstOrDefaultAsync(ct);
            if (genreId == Guid.Empty) throw new NotFoundException(nameof(Genre), q.Genre);
            List<Guid> genreIds = await db.Genres.AsNoTracking().Where(g => g.Id == genreId || g.ParentGenreId == genreId)
                .Select(g => g.Id).ToListAsync(ct);
            tracks = tracks.Where(t => t.GenreId != null && genreIds.Contains(t.GenreId.Value));
        }
        if (!string.IsNullOrWhiteSpace(q.Generator))
        {
            Guid generatorId = await db.AiGenerators.AsNoTracking().Where(g => g.Slug == q.Generator).Select(g => g.Id).FirstOrDefaultAsync(ct);
            if (generatorId == Guid.Empty) throw new NotFoundException(nameof(AiGenerator), q.Generator);
            tracks = tracks.Where(t => t.Provenance != null && t.Provenance.GeneratorId == generatorId);
        }
        if (!string.IsNullOrWhiteSpace(q.Vocals))
        {
            VocalsMode vocals = Enum.Parse<VocalsMode>(q.Vocals, ignoreCase: true);
            tracks = tracks.Where(t => t.Provenance != null && t.Provenance.VocalsMode == vocals);
        }
        if (!string.IsNullOrWhiteSpace(q.Classification))
        {
            AiClassification classification = Enum.Parse<AiClassification>(q.Classification, ignoreCase: true);
            tracks = tracks.Where(t => t.Provenance != null && t.Provenance.AiClassification == classification);
        }
        if (GetPublicTrackListValidator.ReleasedWindows.TryGetValue(q.Released ?? string.Empty, out TimeSpan window))
        {
            DateTime since = clock.GetUtcNow().UtcDateTime - window;
            tracks = tracks.Where(t => t.PublishedAt != null && t.PublishedAt >= since);
        }

        int total = await tracks.CountAsync(ct);
        IQueryable<Track> withRows = tracks
            .Include(t => t.Artist).Include(t => t.Release).Include(t => t.Provenance!).ThenInclude(p => p.Generator);
        IOrderedQueryable<Track> ordered = q.Sort switch
        {
            GetPublicTrackListValidator.SortOldest => withRows.OrderBy(t => t.PublishedAt).ThenBy(t => t.Id),
            GetPublicTrackListValidator.SortTitle => withRows.OrderBy(t => t.Title).ThenBy(t => t.Id),
            _ => withRows.OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id),
        };
        List<Track> page = await ordered.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToListAsync(ct);
        return new PublicTrackListResponse(await ChartTracks.MapAllAsync(db, r2, page, ct), q.Page, q.PageSize, total);
    }
}

public class GetPublicTrackListValidator : AbstractValidator<GetPublicTrackListQuery>
{
    public const string SortNewest = "newest";
    public const string SortOldest = "oldest";
    public const string SortTitle = "title";

    /// <summary>D53 (L5): the release-date filter's values, case-sensitive like the sort, and the period each keeps.</summary>
    public static readonly IReadOnlyDictionary<string, TimeSpan> ReleasedWindows = new Dictionary<string, TimeSpan>
    {
        ["7d"] = TimeSpan.FromDays(7),
        ["30d"] = TimeSpan.FromDays(30),
        ["365d"] = TimeSpan.FromDays(365),
    };

    public GetPublicTrackListValidator()
    {
        // Case-sensitive, lower case (D24 DP4); null means newest.
        RuleFor(x => x.Sort).Must(s => s is null or SortNewest or SortOldest or SortTitle).WithMessage("Unknown sort.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
        RuleFor(x => x.Genre).MaximumLength(120);
        RuleFor(x => x.Generator).MaximumLength(120);
        RuleFor(x => x.Vocals).Must(v => string.IsNullOrWhiteSpace(v) || Enum.TryParse(v, ignoreCase: true, out VocalsMode _))
            .WithMessage("Unknown vocals filter.");
        // D37 AI1: enum names, ignore-case, like vocals. The filter is called "AI use" (PD91, D48; "AI label" under PD63).
        RuleFor(x => x.Classification).Must(c => string.IsNullOrWhiteSpace(c) || Enum.TryParse(c, ignoreCase: true, out AiClassification _))
            .WithMessage("Unknown AI use filter.");
        RuleFor(x => x.Released).Must(r => string.IsNullOrEmpty(r) || ReleasedWindows.ContainsKey(r))
            .WithMessage("Unknown release date filter.");
    }
}

/// <summary>
/// The genres the home page lists (UX2): those with at least <see cref="SeoOptions.MinVisibleItemsToIndex"/> visible
/// tracks, the same rule as the genre sitemap shard, so the root page never links to a noindex genre page.
/// </summary>
public record GetPublicGenreListQuery : IRequest<PublicGenreListResponse>;

public class GetPublicGenreListHandler(IAppDbContext db, IOptions<SeoOptions> options) : IRequestHandler<GetPublicGenreListQuery, PublicGenreListResponse>
{
    public async Task<PublicGenreListResponse> Handle(GetPublicGenreListQuery q, CancellationToken ct)
    {
        int min = options.Value.MinVisibleItemsToIndex;
        List<PublicGenreListItemResponse> genres = await db.Genres.AsNoTracking()
            .Where(g => db.Tracks.WherePubliclyVisible().Count(t => t.GenreId == g.Id) >= min)
            .OrderBy(g => g.Name)
            .Select(g => new PublicGenreListItemResponse(g.Id, g.Name, g.Slug))
            .ToListAsync(ct);
        return new PublicGenreListResponse(genres);
    }
}

public class GetPublicGenreListValidator : AbstractValidator<GetPublicGenreListQuery>;

// ── Sitemaps and robots.txt ──────────────────────────────────────────────────

/// <summary>
/// The sitemap shard kinds (risk-areas P6.5). Each lists only visible, indexable pages: creator, genre and chart pages
/// below the thin-page threshold are left out, as they are noindex.
/// </summary>
public static class SitemapTypes
{
    public const string Pages = "pages";
    public const string Tracks = "tracks";
    public const string Releases = "releases";
    public const string Creators = "creators";
    public const string Genres = "genres";
    public const string Charts = "charts";

    public static readonly string[] All = [Pages, Tracks, Releases, Creators, Genres, Charts];

    public const string StoragePrefix = "seo/sitemaps/";

    public static string Key(string type, int n) => $"{StoragePrefix}{type}-{n}.xml";
}

public class SitemapBuilder(IAppDbContext db, IOptions<SeoOptions> options, IR2Service r2)
{
    public async Task<List<SitemapUrlEntry>> EntriesAsync(string type, CancellationToken ct)
    {
        int min = options.Value.MinVisibleItemsToIndex;
        switch (type)
        {
            case SitemapTypes.Pages:
                return SitemapPaths.Marketing.Select(p => new SitemapUrlEntry(p, null)).ToList();
            case SitemapTypes.Tracks:
                return (await db.Tracks.AsNoTracking().WherePubliclyVisible().OrderBy(t => t.Slug)
                    .Select(t => new { t.Slug, t.UpdatedAt }).ToListAsync(ct))
                    .Select(t => new SitemapUrlEntry(SeoPaths.Track(t.Slug), t.UpdatedAt)).ToList();
            case SitemapTypes.Releases:
                return (await db.Releases.AsNoTracking().WherePubliclyVisible()
                    .Where(r => db.Tracks.WherePubliclyVisible().Any(t => t.ReleaseId == r.Id)).OrderBy(r => r.Slug)
                    .Select(r => new { r.Slug, r.UpdatedAt }).ToListAsync(ct))
                    .Select(r => new SitemapUrlEntry(SeoPaths.Release(r.Slug), r.UpdatedAt)).ToList();
            case SitemapTypes.Creators:
                return (await db.Artists.AsNoTracking().WherePubliclyVisible().Where(a => a.Slug != null)
                    .Where(a => db.Tracks.WherePubliclyVisible().Count(t => t.ArtistId == a.Id) >= min).OrderBy(a => a.Slug)
                    .Select(a => new { a.Slug, a.UpdatedAt }).ToListAsync(ct))
                    .Select(a => new SitemapUrlEntry(SeoPaths.Creator(a.Slug!), a.UpdatedAt)).ToList();
            case SitemapTypes.Genres:
                return (await db.Genres.AsNoTracking()
                    .Where(g => db.Tracks.WherePubliclyVisible().Count(t => t.GenreId == g.Id) >= min).OrderBy(g => g.Slug)
                    .Select(g => g.Slug).ToListAsync(ct))
                    .Select(s => new SitemapUrlEntry(SeoPaths.Genre(s), null)).ToList();
            case SitemapTypes.Charts:
                List<SitemapUrlEntry> charts = [];
                GetChartHandler reader = new(db, r2);
                foreach ((ChartType chartType, string slug) in new[] { (ChartType.OverallTop100, "top-100"), (ChartType.Hype, "hype"), (ChartType.StaffPicks, "staff-picks") })
                {
                    ChartResponse chart = await reader.Handle(new GetChartQuery(chartType, null, null, Math.Max(1, min)), ct);
                    if (chart.Entries.Count >= min) charts.Add(new SitemapUrlEntry(SeoPaths.Chart(slug), chart.ComputedAt));
                }
                return charts;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown sitemap type.");
        }
    }
}

/// <summary>The sitemap index (risk-areas P6.5): every stored shard, with its last write as lastmod.</summary>
public record GetSitemapIndexQuery : IRequest<string>;

public class GetSitemapIndexHandler(IR2Service storage, IAppSettings settings) : IRequestHandler<GetSitemapIndexQuery, string>
{
    public async Task<string> Handle(GetSitemapIndexQuery q, CancellationToken ct)
    {
        string site = settings.BaseUrl.TrimEnd('/');
        IReadOnlyList<R2ObjectInfo> shards = await storage.ListByPrefixAsync(SitemapTypes.StoragePrefix, ct);
        return SitemapShards.Index(shards.OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => ($"{site}/sitemaps/{s.Key[SitemapTypes.StoragePrefix.Length..]}", (DateTime?)s.LastModified)));
    }
}

public class GetSitemapIndexValidator : AbstractValidator<GetSitemapIndexQuery>;

/// <summary>One stored sitemap shard by name (<c>{type}-{n}</c>), or null when there is none.</summary>
public record GetSitemapShardQuery(string Name) : IRequest<byte[]?>;

public class GetSitemapShardHandler(IR2Service storage) : IRequestHandler<GetSitemapShardQuery, byte[]?>
{
    public async Task<byte[]?> Handle(GetSitemapShardQuery q, CancellationToken ct)
    {
        string key = $"{SitemapTypes.StoragePrefix}{q.Name}.xml";
        if (await storage.HeadAsync(key, ct) is null) return null;
        await using Stream stream = await storage.OpenReadAsync(key, ct);
        using MemoryStream copy = new();
        await stream.CopyToAsync(copy, ct);
        return copy.ToArray();
    }
}

public class GetSitemapShardValidator : AbstractValidator<GetSitemapShardQuery>
{
    public GetSitemapShardValidator() =>
        RuleFor(x => x.Name).Matches("^(pages|tracks|releases|creators|genres|charts)-[0-9]{1,5}$").WithMessage("Unknown sitemap.");
}

/// <summary>
/// The generated robots.txt (risk-areas P6.5): the sitemap index, and the API, realtime and job-dashboard paths
/// disallowed. Private app pages are not disallowed on purpose (deviation, run report): they carry
/// <c>X-Robots-Tag: noindex</c>, and Google only sees that header on pages it may fetch; robots.txt is not a way to
/// keep a page out of the index.
/// </summary>
public record GetRobotsTxtQuery : IRequest<string>;

public class GetRobotsTxtHandler(IAppSettings settings) : IRequestHandler<GetRobotsTxtQuery, string>
{
    public static readonly string[] Disallowed = ["/api/", "/hubs/", "/hangfire"];

    public Task<string> Handle(GetRobotsTxtQuery q, CancellationToken ct)
    {
        StringBuilder sb = new();
        sb.Append("User-agent: *\n").Append("Allow: /\n");
        foreach (string path in Disallowed) sb.Append("Disallow: ").Append(path).Append('\n');
        sb.Append('\n').Append("Sitemap: ").Append(settings.BaseUrl.TrimEnd('/')).Append("/sitemap.xml\n");
        return Task.FromResult(sb.ToString());
    }
}

public class GetRobotsTxtValidator : AbstractValidator<GetRobotsTxtQuery>;
