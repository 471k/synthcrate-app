using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Catalog.Search;

/// <summary>
/// D53 (DS3): the text match of catalog search. <c>MATCH … AGAINST</c> is MySQL's, so it lives in Infrastructure
/// (<c>CatalogTextMatch</c>, EF Core's <c>EF.Functions.Match</c> on the FULLTEXT indexes of migration
/// <c>AddCatalogSearchIndexes</c>); the handler composes it with the visibility rule. Each method filters and orders:
/// relevance first when the full-text index is used, then newest, then the id, so paging is stable.
/// </summary>
public interface ICatalogTextMatch
{
    /// <summary>Tracks whose title matches.</summary>
    IOrderedQueryable<Track> Tracks(IQueryable<Track> source, CatalogSearchTerms terms);

    /// <summary>Tracks whose title does not match (the genre and generator matches that rank after).</summary>
    IQueryable<Track> TracksNotMatching(IQueryable<Track> source, CatalogSearchTerms terms);

    /// <summary>Releases whose title matches.</summary>
    IOrderedQueryable<Release> Releases(IQueryable<Release> source, CatalogSearchTerms terms);

    /// <summary>Creators whose first or last name matches (never the email).</summary>
    IOrderedQueryable<Artist> Creators(IQueryable<Artist> source, CatalogSearchTerms terms);

    /// <summary>The ids of those creators, unordered: the tracks whose creator matches (DS6) rank after title matches.</summary>
    IQueryable<Guid> CreatorIdsMatching(IQueryable<Artist> source, CatalogSearchTerms terms);
}
