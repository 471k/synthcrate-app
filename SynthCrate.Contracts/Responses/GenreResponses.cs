namespace SynthCrate.Contracts.Responses;

/// <summary>
/// The genre list every picker reads (D50, <c>GET /api/v1/catalog/genres</c>): each family with its sub-genres, both
/// alphabetical, active and inactive. The creator's picker offers the active ones (and a track's current value); Discover
/// lists the families with at least one visible track (GS5).
/// </summary>
public record GenreOptionsResponse(List<GenreOptionResponse> Items);

/// <summary>A family. <c>VisibleTrackCount</c> counts publicly visible tracks only (the catalog visibility rule).</summary>
public record GenreOptionResponse(Guid Id, string Name, string Slug, bool IsActive, int VisibleTrackCount, List<SubGenreOptionResponse> SubGenres);

public record SubGenreOptionResponse(Guid Id, string Name, string Slug, bool IsActive);

/// <summary>
/// A genre as the admin page lists it (D50): a family (<c>ParentGenreId</c> null) or a sub-genre. <c>TrackCount</c> is
/// every track that has it, whatever its status, deleted tracks left out; <c>VisibleTrackCount</c> the publicly visible ones.
/// </summary>
public record AdminGenreResponse(Guid Id, string Name, string Slug, Guid? ParentGenreId, bool IsActive, int TrackCount, int VisibleTrackCount);

/// <summary>A sub-genre on its family's public page, for the page's filter (D50 GS5).</summary>
public record PublicSubGenreResponse(string Name, string Slug, int VisibleTrackCount);
