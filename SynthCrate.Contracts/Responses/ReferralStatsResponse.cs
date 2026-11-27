namespace SynthCrate.Contracts.Responses;

public record ReferralStatsResponse(
    string? Code,
    int RedemptionCount,
    int DiscountsApplied,
    int ReferrerRewardsApplied);
