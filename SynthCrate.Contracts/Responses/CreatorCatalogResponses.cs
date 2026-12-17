namespace SynthCrate.Contracts.Responses;

/// <summary>A release as its owner sees it (statuses as their enum names).</summary>
public record CreatorReleaseResponse(
    Guid Id,
    string Title,
    string Slug,
    string Status,
    DateTime? PublishedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? DeleteBlockedReason = null,
    string? CoverUrl = null);

/// <summary>
/// A track as its owner sees it (statuses as their enum names). <c>DeleteBlockedReason</c> (D19 DL2) says why the owner
/// can't delete it right now; it is set on the single-track read only. <c>LockedByModeration</c> (PD75): the track or its
/// release is taken down, so its owner can't change it until the decision is reversed. <c>GenreId</c> is the track's
/// family and <c>SubGenreId</c> its sub-genre (D50); both null until chosen.
/// </summary>
public record CreatorTrackResponse(
    Guid Id,
    Guid ReleaseId,
    string Title,
    string Slug,
    string Status,
    Guid? GenreId,
    DateTime? PublishedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    long? OriginalBytes = null,
    string? OriginalContentType = null,
    string? FailureReason = null,
    bool InspectionPending = false,
    string? PublishBlockedReason = null,
    string? DeleteBlockedReason = null,
    bool LockedByModeration = false,
    Guid? SubGenreId = null,
    bool HasPreview = false); // D60 (PD149): the owner can audition the preview on the track page

/// <summary>A release with its tracks, for the creator's catalog editor.</summary>
public record CreatorReleaseWithTracksResponse(CreatorReleaseResponse Release, List<CreatorTrackResponse> Tracks);

public record CreatorReleasePageResponse(List<CreatorReleaseWithTracksResponse> Items, int TotalCount, int Page, int PageSize);
