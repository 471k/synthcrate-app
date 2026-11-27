namespace SynthCrate.Contracts.Responses;

public record SubscriptionResponse(
    Guid Id,
    Guid StudioId,
    Guid? PlanId,
    string BillingInterval,
    Guid? PendingPlanId,
    string? PendingBillingInterval,
    string Status,
    DateTime? TrialExpiresAt,
    DateTime CurrentPeriodEnd,
    DateTime GracePeriodEnd,
    string? StripeSubscriptionId,
    bool CancelAtPeriodEnd = false);
