namespace SynthCrate.Contracts.Responses;

/// <summary>
/// The SEO payload for one public page (risk-areas P6.2): the single source of truth for the SPA's head and the
/// crawler shell. <c>JsonLd</c> is the serialised JSON-LD document, already escaped so it can be placed inside a
/// script element as is.
/// </summary>
public record SeoPayloadResponse(
    string Title,
    string Description,
    string Canonical,
    string Robots,
    SeoOpenGraphResponse Og,
    string JsonLd,
    string Heading,
    List<SeoLinkResponse> Links);

/// <summary>Open Graph tags. <c>Audio</c> is set only when a public preview exists (none is built yet).</summary>
public record SeoOpenGraphResponse(string Type, string Title, string Description, string Url, string Image, string? Audio);

/// <summary>A link the page shows (tracks on a release or chart), repeated in the crawler shell's body.</summary>
public record SeoLinkResponse(string Text, string Href);

/// <summary>A public release page (risk-areas P6): the release and its publicly visible tracks.</summary>
public record PublicReleaseResponse(
    Guid Id, string Title, string Slug, string CreatorName, string? CreatorSlug, DateTime? PublishedAt, List<PublicReleaseTrackResponse> Tracks);

public record PublicReleaseTrackResponse(Guid Id, string Title, string Slug, int? DurationMs, string? GeneratorName);

/// <summary>A public genre page (risk-areas P6): the genre and its most recent publicly visible tracks.</summary>
public record PublicGenreResponse(Guid Id, string Name, string Slug, List<ChartTrackResponse> Tracks);

/// <summary>The newest publicly visible tracks (UX2, the catalog front page).</summary>
public record PublicTrackListResponse(List<ChartTrackResponse> Tracks);

/// <summary>The genres with enough visible tracks to be indexed (UX2, the catalog front page).</summary>
public record PublicGenreListResponse(List<PublicGenreListItemResponse> Genres);

public record PublicGenreListItemResponse(Guid Id, string Name, string Slug);
