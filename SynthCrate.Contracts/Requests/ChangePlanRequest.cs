namespace SynthCrate.Contracts.Requests;

public record ChangePlanRequest(Guid PlanId, string BillingInterval);
