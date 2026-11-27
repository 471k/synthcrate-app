using MediatR;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Application.Platform.Commands;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;

namespace SynthCrate.API.Endpoints;

public static class PlatformEndpoints
{
    /// <summary>Dormant (Features:Billing, extraction P4): the admin's subscription, revenue, refund and plan-usage
    /// routes. Mapped only when the switch is on (FeatureSwitchExtensions.MapDormantModules).</summary>
    public static void MapPlatformBillingEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/platform")
            .RequireAuthorization("AdminOnly");

        group.MapGet("mrr-history", GetMrrHistory);
        group.MapGet("mrr-movements", GetMrrMovements);
        group.MapGet("revenue-retention", GetRevenueRetention);
        group.MapGet("subscriptions", GetSubscriptions);
        group.MapPost("subscriptions/backfill-billed-amounts", BackfillSubscriptionBilledAmounts);
        group.MapPost("subscriptions/backfill-revenue-ledger", BackfillRevenueLedger);
        group.MapPatch("subscriptions/{studioId:guid}/trial", ExtendTrial);
        group.MapPost("studios/{studioId:guid}/subscription/activate", ActivateSubscriptionManually);
        group.MapPost("studios/{studioId:guid}/subscription/dunning-exclusion", SetDunningExclusion);
        group.MapPatch("subscriptions/{studioId:guid}/cancel", CancelSubscription);
        group.MapGet("studios/{studioId:guid}/subscription/cancel-quote", GetCancellationQuote);
        group.MapGet("refunds/failed", GetFailedRefunds);
        group.MapGet("plan-usage-report", GetPlanUsageReport);
    }

    /// <summary>Dormant (Features:Referrals, extraction P4): the admin's referral-code routes.</summary>
    public static void MapPlatformReferralEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/platform")
            .RequireAuthorization("AdminOnly");

        group.MapGet("referral-codes", GetReferralCodes);
        group.MapPatch("referral-codes/{id:guid}/deactivate", DeactivateReferralCode);
        group.MapPost("studios/{studioId:guid}/referral-codes", GenerateReferralCodeForStudio);
        group.MapPatch("referral-codes/{id:guid}/reactivate", ReactivateReferralCode);
        group.MapDelete("referral-codes/{id:guid}", DeleteReferralCode);
    }

    public static void MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/platform")
            .RequireAuthorization("AdminOnly");

        group.MapGet("stats", GetStats);
        group.MapGet("help-search-insights", GetHelpSearchInsights);
        group.MapGet("audit-log", GetAuditLog);
        group.MapGet("audit-log/vocabulary", GetAuditLogVocabulary);
        group.MapGet("traffic/live", GetLiveTrafficSnapshot);
        group.MapGet("traffic/history", GetTrafficHistory);
        group.MapGet("traffic/breakdown", GetTrafficBreakdown);

    }

    private static async Task<IResult> GetStats(
        ISender mediator,
        CancellationToken ct)
    {
        PlatformStatsResponse result = await mediator.Send(new GetPlatformStatsQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetMrrHistory(
        ISender mediator,
        int? months,
        CancellationToken ct)
    {
        List<MrrDataPointResponse> result =
            await mediator.Send(new GetMrrHistoryQuery(Math.Clamp(months ?? 12, 1, 24)), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetMrrMovements(
        ISender mediator,
        int? months,
        CancellationToken ct)
    {
        List<MrrMovementsDataPointResponse> result =
            await mediator.Send(new GetMrrMovementsQuery(Math.Clamp(months ?? 12, 1, 24)), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetRevenueRetention(
        ISender mediator,
        CancellationToken ct)
    {
        RevenueRetentionResponse result = await mediator.Send(new GetRevenueRetentionQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetSubscriptions(
        ISender mediator,
        CancellationToken ct,
        Guid? studioId = null)
    {
        List<PlatformSubscriptionResponse> result =
            await mediator.Send(new GetPlatformSubscriptionsQuery(studioId), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> BackfillSubscriptionBilledAmounts(
        ISender mediator,
        CancellationToken ct)
    {
        BackfillSubscriptionBilledAmountsResponse result =
            await mediator.Send(new BackfillSubscriptionBilledAmountsCommand(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> BackfillRevenueLedger(
        ISender mediator,
        CancellationToken ct)
    {
        BackfillRevenueLedgerResponse result = await mediator.Send(new BackfillRevenueLedgerCommand(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ExtendTrial(
        Guid studioId,
        ExtendTrialRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ExtendTrialCommand(studioId, request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetReferralCodes(
        ISender mediator,
        CancellationToken ct,
        Guid? studioId = null)
    {
        List<PlatformReferralCodeResponse> result =
            await mediator.Send(new GetPlatformReferralCodesQuery(studioId), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> DeactivateReferralCode(
        Guid id,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new DeactivateReferralCodeCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ActivateSubscriptionManually(
        Guid studioId,
        ActivateSubscriptionManuallyRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(
            new ActivateSubscriptionManuallyCommand(studioId, request.PlanId, request.Note), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> SetDunningExclusion(
        Guid studioId,
        SetDunningExclusionRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new SetDunningExclusionCommand(studioId, request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> CancelSubscription(
        Guid studioId,
        CancelSubscriptionRequest? request,
        ISender mediator,
        CancellationToken ct)
    {
        // The override is validated by name in CancelSubscriptionValidator (422 for an unknown value), not parsed here.
        AdminCancellationConfirmation? confirmed = request is null
            ? null
            : new AdminCancellationConfirmation(request.ConfirmedStatus, request.ConfirmedInvoiceId, request.ConfirmedRefundAmount);
        await mediator.Send(new CancelSubscriptionCommand(studioId, request?.Override, request?.Reason, confirmed), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetCancellationQuote(
        Guid studioId,
        ISender mediator,
        CancellationToken ct)
    {
        AdminCancellationQuoteResponse result = await mediator.Send(new GetAdminCancellationQuoteQuery(studioId), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetFailedRefunds(
        ISender mediator,
        CancellationToken ct)
    {
        FailedSubscriptionRefundsResponse result = await mediator.Send(new GetFailedSubscriptionRefundsQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GenerateReferralCodeForStudio(
        Guid studioId,
        GenerateReferralCodeForStudioRequest? request,
        ISender mediator,
        CancellationToken ct)
    {
        PlatformReferralCodeResponse result =
            await mediator.Send(new AdminGenerateReferralCodeCommand(studioId, request?.ExpiresAt), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ReactivateReferralCode(
        Guid id,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ReactivateReferralCodeCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteReferralCode(
        Guid id,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new DeleteReferralCodeCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetPlanUsageReport(
        ISender mediator,
        CancellationToken ct)
    {
        PlanUsageReportResponse result = await mediator.Send(new GetPlanUsageReportQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetHelpSearchInsights(
        ISender mediator,
        CancellationToken ct,
        int? days = null)
    {
        HelpSearchInsightsResponse result =
            await mediator.Send(new GetHelpSearchInsightsQuery(Math.Clamp(days ?? 30, 1, 365)), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetAuditLog(
        ISender mediator,
        CancellationToken ct,
        string? action = null,
        string? targetType = null,
        DateTime? from = null,
        DateTime? to = null,
        int page = 1,
        int pageSize = 20,
        Guid? targetId = null,
        Guid? actorUserId = null)
    {
        AuditLogPageResponse result = await mediator.Send(
            new GetAuditLogQuery(action, targetType, from, to, page, pageSize, actorUserId, targetId), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetAuditLogVocabulary(ISender mediator, CancellationToken ct)
    {
        AuditLogVocabularyResponse result = await mediator.Send(new GetAuditLogVocabularyQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetLiveTrafficSnapshot(
        ISender mediator,
        CancellationToken ct)
    {
        LiveTrafficSnapshotResponse result = await mediator.Send(new GetLiveTrafficSnapshotQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetTrafficHistory(
        ISender mediator,
        CancellationToken ct,
        int? days = null)
    {
        // Range clamping is the handler's job (GetTrafficHistoryQuery.cs) — the sole source of
        // truth, so the bound only needs to change in one place.
        TrafficHistoryResponse result = await mediator.Send(new GetTrafficHistoryQuery(days ?? 30), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetTrafficBreakdown(
        ISender mediator,
        CancellationToken ct,
        int? days = null)
    {
        // Range clamping is the handler's job (GetTrafficBreakdownQuery.cs) — the sole source of
        // truth, so the bound only needs to change in one place.
        TrafficBreakdownResponse result = await mediator.Send(new GetTrafficBreakdownQuery(days ?? 30), ct);
        return Results.Ok(result);
    }

}
