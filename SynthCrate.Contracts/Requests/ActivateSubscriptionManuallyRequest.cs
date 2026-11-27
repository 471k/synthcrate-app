namespace SynthCrate.Contracts.Requests;

public record ActivateSubscriptionManuallyRequest(Guid PlanId, string? Note);
