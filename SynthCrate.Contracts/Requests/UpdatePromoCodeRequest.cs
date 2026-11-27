namespace SynthCrate.Contracts.Requests;

public record UpdatePromoCodeRequest(
    string Code,
    decimal? AmountFixed,
    decimal? AmountPercent,
    bool IsActive,
    DateTime? ExpiresAt = null,
    int? MaxRedemptions = null);
