using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog.Search;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// D53 (DS3): catalog search's text match on MySQL. Full text: <c>MATCH(Title)</c> (tracks, releases) and
/// <c>MATCH(FirstName, LastName)</c> (creators) <c>AGAINST(… IN BOOLEAN MODE)</c>, each on its own FULLTEXT index
/// (migration <c>AddCatalogSearchIndexes</c>); MATCH needs exactly an index's columns. Short words only: an escaped
/// prefix LIKE on the start of the text or of any word in it.
/// </summary>
public class CatalogTextMatch : ICatalogTextMatch
{
    private static readonly string Escape = CatalogSearchTerms.LikeEscape.ToString();

    public IOrderedQueryable<Track> Tracks(IQueryable<Track> source, CatalogSearchTerms terms)
    {
        if (terms.BooleanQuery is string b)
        {
            return source.Where(t => EF.Functions.Match(t.Title, b, MySqlMatchSearchMode.Boolean) > 0)
                .OrderByDescending(t => EF.Functions.Match(t.Title, b, MySqlMatchSearchMode.Boolean))
                .ThenByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id);
        }
        return source.Where(t => EF.Functions.Like(t.Title, terms.LikePrefix, Escape) || EF.Functions.Like(t.Title, terms.LikeWordPrefix, Escape))
            .OrderByDescending(t => t.PublishedAt).ThenByDescending(t => t.Id);
    }

    public IQueryable<Track> TracksNotMatching(IQueryable<Track> source, CatalogSearchTerms terms)
    {
        if (terms.BooleanQuery is string b)
            return source.Where(t => !(EF.Functions.Match(t.Title, b, MySqlMatchSearchMode.Boolean) > 0));
        return source.Where(t => !EF.Functions.Like(t.Title, terms.LikePrefix, Escape) && !EF.Functions.Like(t.Title, terms.LikeWordPrefix, Escape));
    }

    public IOrderedQueryable<Release> Releases(IQueryable<Release> source, CatalogSearchTerms terms)
    {
        if (terms.BooleanQuery is string b)
        {
            return source.Where(r => EF.Functions.Match(r.Title, b, MySqlMatchSearchMode.Boolean) > 0)
                .OrderByDescending(r => EF.Functions.Match(r.Title, b, MySqlMatchSearchMode.Boolean))
                .ThenByDescending(r => r.PublishedAt).ThenByDescending(r => r.Id);
        }
        return source.Where(r => EF.Functions.Like(r.Title, terms.LikePrefix, Escape) || EF.Functions.Like(r.Title, terms.LikeWordPrefix, Escape))
            .OrderByDescending(r => r.PublishedAt).ThenByDescending(r => r.Id);
    }

    public IQueryable<Guid> CreatorIdsMatching(IQueryable<Artist> source, CatalogSearchTerms terms) =>
        (terms.BooleanQuery is string b
            ? source.Where(a => EF.Functions.Match(new[] { a.FirstName, a.LastName }, b, MySqlMatchSearchMode.Boolean) > 0)
            : source.Where(a => EF.Functions.Like(a.FirstName, terms.LikePrefix, Escape) || EF.Functions.Like(a.LastName, terms.LikePrefix, Escape)
                             || EF.Functions.Like(a.FirstName, terms.LikeWordPrefix, Escape) || EF.Functions.Like(a.LastName, terms.LikeWordPrefix, Escape)))
        .Select(a => a.Id);

    public IOrderedQueryable<Artist> Creators(IQueryable<Artist> source, CatalogSearchTerms terms)
    {
        if (terms.BooleanQuery is string b)
        {
            return source.Where(a => EF.Functions.Match(new[] { a.FirstName, a.LastName }, b, MySqlMatchSearchMode.Boolean) > 0)
                .OrderByDescending(a => EF.Functions.Match(new[] { a.FirstName, a.LastName }, b, MySqlMatchSearchMode.Boolean))
                .ThenByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id);
        }
        return source.Where(a => EF.Functions.Like(a.FirstName, terms.LikePrefix, Escape) || EF.Functions.Like(a.LastName, terms.LikePrefix, Escape)
                              || EF.Functions.Like(a.FirstName, terms.LikeWordPrefix, Escape) || EF.Functions.Like(a.LastName, terms.LikeWordPrefix, Escape))
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id);
    }
}
