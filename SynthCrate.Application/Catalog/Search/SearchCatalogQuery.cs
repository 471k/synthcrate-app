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
/// catalog read. Tracks by title, releases by title, creators by name. Tracks rank in three tiers (DS6): title matches
/// (relevance, then newest), then tracks whose creator's name matches, then tracks whose genre, sub-genre or generator
/// name starts with one of the words (both newest first). Every group goes through <see cref="CatalogVisibility"/>, counts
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
        IQueryable<Track> notByTitle = match.TracksNotMatching(visible, terms);
        IQueryable<Guid> creatorIds = match.CreatorIdsMatching(db.Artists.AsNoTracking().WherePubliclyVisible(), terms);

        // The genre and generator lists are small managed tables: their names are matched here, word by word, as
        // prefixes (DS3), instead of building an OR of LIKEs.
        List<Guid> genreIds = Matching(await db.Genres.AsNoTracking().Select(g => new IdName(g.Id, g.Name)).ToListAsync(ct), terms);
        List<Guid> generatorIds = Matching(await db.AiGenerators.AsNoTracking().Select(g => new IdName(g.Id, g.Name)).ToListAsync(ct), terms);

        List<IQueryable<Track>> tiers =
        [
            match.Tracks(visible, terms),
            notByTitle.Where(t => creatorIds.Contains(t.ArtistId))
                .OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id),
        ];
        if (genreIds.Count > 0 || generatorIds.Count > 0)
        {
            tiers.Add(notByTitle.Where(t => !creatorIds.Contains(t.ArtistId))
                .Where(t => (t.GenreId != null && genreIds.Contains(t.GenreId.Value))
                         || (t.SubGenreId != null && genreIds.Contains(t.SubGenreId.Value))
                         || (t.Provenance != null && generatorIds.Contains(t.Provenance.GeneratorId)))
                .OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id));
        }

        // One window of size + 1 rows across the tiers in order: each tier's count (bounded) says where the window
        // starts in the next one.
        int bound = Math.Max(offset + size, CountCap) + 1;
        int skip = offset;
        int total = 0;
        List<Track> rows = [];
        foreach (IQueryable<Track> tier in tiers)
        {
            int count = await tier.Take(bound).CountAsync(ct);
            total += count;
            if (rows.Count < size + 1 && skip < count)
                rows.AddRange(await WithRows(tier).Skip(skip).Take(size + 1 - rows.Count).ToListAsync(ct));
            skip = Math.Max(0, skip - count);
        }

        bool hasMore = rows.Count > size;
        List<ChartTrackResponse> items = await ChartTracks.MapAllAsync(db, r2, rows.Take(size).ToList(), ct);
        return Group(items, total, hasMore);
    }

    private sealed record IdName(Guid Id, string Name);

    private static List<Guid> Matching(List<IdName> rows, CatalogSearchTerms terms) =>
        rows.Where(r => terms.Words.Any(w => r.Name.StartsWith(w, StringComparison.OrdinalIgnoreCase))).Select(r => r.Id).ToList();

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
