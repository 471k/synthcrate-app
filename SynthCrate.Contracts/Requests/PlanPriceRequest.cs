namespace SynthCrate.Contracts.Requests;

public record PlanPriceRequest(
    string Interval,
    decimal Price,
    string? StripePriceId = null,
    bool IsActive = true);
