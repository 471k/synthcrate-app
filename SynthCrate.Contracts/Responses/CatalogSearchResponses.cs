namespace SynthCrate.Contracts.Responses;

/// <summary>
/// D53 (DS4): a catalog search. <c>Type</c> is all, tracks, releases or creators; a group is null when the type leaves
/// it out. Track items are the catalog's track rows (<see cref="ChartTrackResponse"/>).
/// </summary>
public record CatalogSearchResponse(
    string Type,
    int Page,
    CatalogSearchGroup<ChartTrackResponse>? Tracks,
    CatalogSearchGroup<CatalogSearchReleaseItem>? Releases,
    CatalogSearchGroup<CatalogSearchCreatorItem>? Creators);

/// <summary>
/// One group of results. <c>Count</c> is capped at 50; <c>CountCapped</c> says there are more ("50+"). <c>HasMore</c>:
/// another page exists.
/// </summary>
public record CatalogSearchGroup<T>(List<T> Items, int Count, bool CountCapped, bool HasMore);

public record CatalogSearchReleaseItem(
    Guid Id, string Title, string Slug, string CreatorName, string? CreatorSlug, string? CoverUrl, DateTime? PublishedAt);

public record CatalogSearchCreatorItem(Guid Id, string Name, string Slug, string? ImageUrl);
