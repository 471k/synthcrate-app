using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog.Search;

/// <summary>
/// D53 (PD85, DS1–DS8): catalog search, <c>GET /api/v1/search?q=&amp;type=&amp;page=</c>. Anonymous, like every public
/// catalog read. Tracks by title, releases by title, creators by name; tracks whose genre, sub-genre or generator name
/// starts with the text come after the title matches. Every group goes through <see cref="CatalogVisibility"/>, counts
/// included, so nothing hidden is found or counted. <c>all</c>: up to five of each, counts capped at 50 ("50+");
/// one type: 20 a page, pages 1–10, and whether there is more. The text is never logged or stored.
/// </summary>
public record SearchCatalogQuery(string? Q, string? Type, int Page = 1) : IRequest<CatalogSearchResponse>;

public class SearchCatalogHandler(IAppDbContext db, IR2Service r2, ICatalogTextMatch match)
    : IRequestHandler<SearchCatalogQuery, CatalogSearchResponse>
{
    public const int AllGroupSize = 5;
    public const int PageSize = 20;
    public const int CountCap = 50;

    public async Task<CatalogSearchResponse> Handle(SearchCatalogQuery query, CancellationToken ct)
    {
        CatalogSearchTerms terms = CatalogSearchTerms.Parse(query.Q!);
        string type = string.IsNullOrEmpty(query.Type) ? SearchCatalogValidator.TypeAll : query.Type;
        bool all = type == SearchCatalogValidator.TypeAll;
        int page = all ? 1 : query.Page;
        int size = all ? AllGroupSize : PageSize;
        int offset = (page - 1) * size;

        CatalogSearchGroup<ChartTrackResponse>? tracks = all || type == SearchCatalogValidator.TypeTracks
            ? await TracksAsync(terms, offset, size, ct) : null;
        CatalogSearchGroup<CatalogSearchReleaseItem>? releases = all || type == SearchCatalogValidator.TypeReleases
            ? await ReleasesAsync(terms, offset, size, ct) : null;
        CatalogSearchGroup<CatalogSearchCreatorItem>? creators = all || type == SearchCatalogValidator.TypeCreators
            ? await CreatorsAsync(terms, offset, size, ct) : null;
        return new CatalogSearchResponse(type, page, tracks, releases, creators);
    }

    private async Task<CatalogSearchGroup<ChartTrackResponse>> TracksAsync(CatalogSearchTerms terms, int offset, int size, CancellationToken ct)
    {
        IQueryable<Track> visible = db.Tracks.AsNoTracking().WherePubliclyVisible();
        IOrderedQueryable<Track> byTitle = match.Tracks(visible, terms);

        // Ranked after the title matches (DS3): tracks in a genre or sub-genre, or from a generator, whose name starts
        // with the text. Names are matched as typed (escaped), not split into words.
        List<Guid> genreIds = await db.Genres.AsNoTracking()
            .Where(g => EF.Functions.Like(g.Name, terms.LikePrefix, CatalogSearchTerms.LikeEscape.ToString()))
            .Select(g => g.Id).ToListAsync(ct);
        List<Guid> generatorIds = await db.AiGenerators.AsNoTracking()
            .Where(g => EF.Functions.Like(g.Name, terms.LikePrefix, CatalogSearchTerms.LikeEscape.ToString()))
            .Select(g => g.Id).ToListAsync(ct);
        IOrderedQueryable<Track>? byFacet = genreIds.Count == 0 && generatorIds.Count == 0
            ? null
            : match.TracksNotMatching(visible, terms)
                .Where(t => (t.GenreId != null && genreIds.Contains(t.GenreId.Value))
                         || (t.SubGenreId != null && genreIds.Contains(t.SubGenreId.Value))
                         || (t.Provenance != null && generatorIds.Contains(t.Provenance.GeneratorId)))
                .OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id);

        int titleCount = await byTitle.Take(Math.Max(offset + size, CountCap) + 1).CountAsync(ct);
        int facetCount = byFacet is null ? 0 : await byFacet.Take(Math.Max(offset + size, CountCap) + 1).CountAsync(ct);

        List<Track> rows = [];
        if (offset < titleCount)
            rows.AddRange(await WithRows(byTitle).Skip(offset).Take(size + 1).ToListAsync(ct));
        if (rows.Count < size + 1 && byFacet is not null)
            rows.AddRange(await WithRows(byFacet).Skip(Math.Max(0, offset - titleCount)).Take(size + 1 - rows.Count).ToListAsync(ct));

        bool hasMore = rows.Count > size;
        List<ChartTrackResponse> items = await ChartTracks.MapAllAsync(db, r2, rows.Take(size).ToList(), ct);
        return Group(items, titleCount + facetCount, hasMore);
    }

    private static IQueryable<Track> WithRows(IQueryable<Track> tracks) =>
        tracks.Include(t => t.Artist).Include(t => t.Release).Include(t => t.Provenance!).ThenInclude(p => p.Generator);

    private async Task<CatalogSearchGroup<CatalogSearchReleaseItem>> ReleasesAsync(CatalogSearchTerms terms, int offset, int size, CancellationToken ct)
    {
        IOrderedQueryable<Release> ordered = match.Releases(db.Releases.AsNoTracking().WherePubliclyVisible(), terms);
        int count = await ordered.Take(CountCap + 1).CountAsync(ct);
        List<Release> rows = await ordered.Include(r => r.Artist).Skip(offset).Take(size + 1).ToListAsync(ct);
        List<CatalogSearchReleaseItem> items = rows.Take(size)
            .Select(r => new CatalogSearchReleaseItem(r.Id, r.Title, r.Slug, PublicTrackMapping.CreatorName(r.Artist), r.Artist.Slug,
                ReleaseCoverUrls.Of(r2, r.CoverObjectKey), r.PublishedAt))
            .ToList();
        return Group(items, count, rows.Count > size);
    }

    private async Task<CatalogSearchGroup<CatalogSearchCreatorItem>> CreatorsAsync(CatalogSearchTerms terms, int offset, int size, CancellationToken ct)
    {
        // A creator is found once their page has something on it: a slug and at least one publicly visible track
        // (D53-C, the sitemap's thin-page rule in spirit). Their email is never searched.
        IQueryable<Track> visibleTracks = db.Tracks.AsNoTracking().WherePubliclyVisible();
        IQueryable<Artist> findable = db.Artists.AsNoTracking().WherePubliclyVisible()
            .Where(a => a.Slug != null && visibleTracks.Any(t => t.ArtistId == a.Id));
        IOrderedQueryable<Artist> ordered = match.Creators(findable, terms);
        int count = await ordered.Take(CountCap + 1).CountAsync(ct);
        List<Artist> rows = await ordered.Skip(offset).Take(size + 1).ToListAsync(ct);
        List<CatalogSearchCreatorItem> items = rows.Take(size)
            .Select(a => new CatalogSearchCreatorItem(a.Id, PublicTrackMapping.CreatorName(a), a.Slug!,
                string.IsNullOrWhiteSpace(a.ProfileImageUrl) ? null : a.ProfileImageUrl))
            .ToList();
        return Group(items, count, rows.Count > size);
    }

    private static CatalogSearchGroup<T> Group<T>(List<T> items, int count, bool hasMore) =>
        new(items, Math.Min(count, CountCap), count > CountCap, hasMore);
}

public class SearchCatalogValidator : AbstractValidator<SearchCatalogQuery>
{
    public const string TypeAll = "all";
    public const string TypeTracks = "tracks";
    public const string TypeReleases = "releases";
    public const string TypeCreators = "creators";
    public const int MinLength = 2;
    public const int MaxLength = 100;
    public const int MaxPage = 10;

    public SearchCatalogValidator()
    {
        // The messages never repeat the text.
        RuleFor(x => x.Q).Must(q => q is not null && q.Trim().Length is >= MinLength and <= MaxLength)
            .WithMessage($"Type between {MinLength} and {MaxLength} characters to search.");
        RuleFor(x => x.Type).Must(t => string.IsNullOrEmpty(t) || t is TypeAll or TypeTracks or TypeReleases or TypeCreators)
            .WithMessage("Unknown search type.");
        RuleFor(x => x.Page).InclusiveBetween(1, MaxPage).WithMessage($"Page must be between 1 and {MaxPage}.");
    }
}
