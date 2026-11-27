namespace SynthCrate.Contracts.Requests;

public record CreateSubscriptionRequest(Guid PlanId, string BillingInterval);
