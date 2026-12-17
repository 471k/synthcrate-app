using SynthCrate.Contracts.Responses.Public;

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
    Guid Id, string Title, string Slug, string CreatorName, string? CreatorSlug, DateTime? PublishedAt, List<PublicReleaseTrackResponse> Tracks,
    string? CoverUrl = null);

/// <summary>
/// A track on a public release page. <c>AiClassification</c> (PD100, D49) is the AS1 label, "FullyAi" or "AiAssisted",
/// as on every other track row (<see cref="ChartTrackResponse"/>); null without provenance. D58 (PD132):
/// <c>PartOrigins</c> is the row's five-letter part code, as on <see cref="ChartTrackResponse"/>; null without provenance.
/// </summary>
public record PublicReleaseTrackResponse(
    Guid Id, string Title, string Slug, int? DurationMs, string? GeneratorName, string? AiClassification = null,
    string? PartOrigins = null, bool HasPreview = false); // D60 (PD149): as on ChartTrackResponse

/// <summary>
/// A public genre page (risk-areas P6): the genre (a family, D50) and its most recent publicly visible tracks, all of
/// them or those of the sub-genre asked for. <c>SubGenres</c> (D50 GS5) are the family's sub-genres, alphabetical, each
/// with its count of visible tracks, for the page's filter.
/// </summary>
public record PublicGenreResponse(
    Guid Id, string Name, string Slug, List<ChartTrackResponse> Tracks, List<PublicSubGenreResponse>? SubGenres = null);

/// <summary>
/// A public creator page (UX3; photo and header image since D16): who they are, their linked social accounts, their visible tracks (newest first, at most
/// 50) and their releases with at least one visible track. No portfolio, rating, review count or own-profile flag.
/// </summary>
public record PublicCreatorResponse(
    Guid Id, string Name, string Slug, string? Bio, string? ProfileImageUrl, string? HeaderImageUrl,
    List<PublicSocialLinkResponse> SocialLinks, List<ChartTrackResponse> Tracks, List<PublicCreatorReleaseResponse> Releases);

public record PublicCreatorReleaseResponse(Guid Id, string Title, string Slug, DateTime? PublishedAt, int TrackCount, string? CoverUrl = null);

/// <summary>A page of publicly visible tracks, newest first (UX2 home page; UX4 `/discover` with filters).</summary>
public record PublicTrackListResponse(List<ChartTrackResponse> Tracks, int Page, int PageSize, int TotalCount);

/// <summary>The genres with enough visible tracks to be indexed (UX2, the catalog front page).</summary>
public record PublicGenreListResponse(List<PublicGenreListItemResponse> Genres);

public record PublicGenreListItemResponse(Guid Id, string Name, string Slug);
