namespace SynthCrate.Contracts.Responses;

public record StudioPlanUsageRow(
    Guid StudioId, string StudioName, string PlanName,
    int ArtistCount, int? MaxArtists,
    int NotificationsThisMonth, int? MaxNotificationsPerMonth,
    double StorageGbUsed, int? MaxStorageGb);

public record PlanUsageReportResponse(List<StudioPlanUsageRow> Studios);
