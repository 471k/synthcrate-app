namespace SynthCrate.Contracts.Requests;

public record CreateCheckoutRequest(Guid PlanId, string BillingInterval, string SuccessUrl, string CancelUrl);
