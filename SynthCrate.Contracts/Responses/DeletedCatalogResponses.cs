namespace SynthCrate.Contracts.Responses;

/// <summary>
/// One deleted track or release within the restore window (D19 P3). <c>Type</c> is "Track" or "Release";
/// <c>TrackCount</c> is the number of tracks a release restore brings back (1 for a track); <c>StoragePurged</c> means
/// the audio is gone and a restore is refused.
/// </summary>
public record DeletedCatalogItemResponse(
    Guid Id, string Type, string Title, string CreatorName, DateTime DeletedAt, int DaysLeft, bool StoragePurged, int TrackCount);

public record DeletedCatalogPageResponse(List<DeletedCatalogItemResponse> Items, int TotalCount, int Page, int PageSize, int RestoreDays);
