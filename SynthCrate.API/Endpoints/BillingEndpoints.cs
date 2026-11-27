using Microsoft.AspNetCore.Mvc;
using MediatR;
using SynthCrate.Application.Billing;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Application.Billing.Commands.CreateBillingPortal;
using SynthCrate.Application.Billing.Queries;
using SynthCrate.Application.Payments.Commands;
using SynthCrate.Application.Plans.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;
using Stripe;
using Stripe.Checkout;
using System.Collections.Generic;
using System.Security.Claims;

namespace SynthCrate.API.Endpoints;

public static class BillingEndpoints
{
    /// <summary>Plans are active (instructions §9.5): always mapped, whatever Features:Billing says. Same paths as
    /// before the split, so the plan management pages are unchanged.</summary>
    public static void MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder plansGroup = app.MapGroup("/api/v1/billing")
            .RequireAuthorization();

        plansGroup.MapGet("/plans", GetPlans).RequireAuthorization("LabelManagerOnly");
        plansGroup.MapPost("/plans", CreatePlan).RequireAuthorization("AdminOnly");
        plansGroup.MapPut("/plans/{id:guid}", UpdatePlan).RequireAuthorization("AdminOnly");
        plansGroup.MapDelete("/plans/{id:guid}", DeletePlan).RequireAuthorization("AdminOnly");
    }

    /// <summary>Dormant (Features:Billing, extraction P4): studio subscriptions and the Stripe billing webhook.
    /// Mapped only when the switch is on (FeatureSwitchExtensions.MapDormantModules).</summary>
    public static void MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder billingGroup = app.MapGroup("/api/v1/billing")
            .RequireAuthorization();

        billingGroup.MapGet("/subscription", GetSubscription).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapGet("/usage", GetPlanUsage).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapPost("/subscription", CreateSubscription).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapPost("/subscription/checkout", CreateCheckout)
            .RequireAuthorization("LabelManagerOnly").RequireRateLimiting("billing");
        billingGroup.MapPost("/subscription/checkout/finalize", FinalizeCheckout)
            .RequireAuthorization("LabelManagerOnly").RequireRateLimiting("billing");
        billingGroup.MapPut("/subscription/plan", ChangePlan).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapDelete("/subscription/plan/pending", CancelPlanChange).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapGet("/subscription/cancel/quote", GetCancellationQuote).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapPost("/subscription/cancel", CancelMySubscription).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapDelete("/subscription/cancel", KeepMySubscription).RequireAuthorization("LabelManagerOnly");
        billingGroup.MapPost("/portal", CreateBillingPortalSession).RequireAuthorization("LabelManagerOnly");

        RouteGroupBuilder webhookGroup = app.MapGroup("/api/v1/webhooks/stripe");

        webhookGroup.MapPost("/billing", HandleBillingWebhook).AllowAnonymous();
    }

    private static async Task<IResult> GetPlans(
        ClaimsPrincipal user,
        ISender mediator,
        CancellationToken ct)
    {
        List<PlanResponse> result = await mediator.Send(
            new GetPlansQuery(IncludeRetired: user.IsInRole("admin")), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreatePlan(
        CreatePlanRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        PlanResponse result = await mediator.Send(new CreatePlanCommand(request), ct);
        return Results.Created($"/api/v1/billing/plans/{result.Id}", result);
    }

    private static async Task<IResult> UpdatePlan(
        Guid id,
        UpdatePlanRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        PlanResponse result = await mediator.Send(new UpdatePlanCommand(id, request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> DeletePlan(
        Guid id,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new DeletePlanCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetSubscription(
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new GetSubscriptionQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPlanUsage(
        ISender mediator,
        CancellationToken ct)
    {
        PlanUsageResponse? result = await mediator.Send(new GetPlanUsageQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateSubscription(
        CreateSubscriptionRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new CreateSubscriptionCommand(request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateCheckout(
        CreateCheckoutRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        CheckoutSessionResponse result = await mediator.Send(new CreateSubscriptionCheckoutCommand(request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> FinalizeCheckout(
        FinalizeCheckoutRequest request,
        [FromServices] IDormantStudioContext dormantStudio,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse? result = await mediator.Send(
            new ActivateCheckoutSubscriptionCommand(request.SessionId, await dormantStudio.RequireStudioIdAsync(ct)), ct);

        // Null = checkout not yet completed at Stripe; tell the client to keep waiting.
        return result is null ? Results.Accepted() : Results.Ok(result);
    }

    private static async Task<IResult> ChangePlan(
        ChangePlanRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new ChangePlanCommand(request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CancelPlanChange(
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new CancelPlanChangeCommand(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetCancellationQuote(
        ISender mediator,
        CancellationToken ct)
    {
        CancellationQuoteResponse result = await mediator.Send(new GetCancellationQuoteQuery(), ct);
        return Results.Ok(result);
    }

    // The body is the quote the owner confirmed (E05b-2, O07). Required: no quote, no cancellation.
    private static async Task<IResult> CancelMySubscription(
        CancelMySubscriptionRequest request,
        [FromServices] IDormantStudioContext dormantStudio,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new CancelMySubscriptionCommand(await dormantStudio.RequireStudioIdAsync(ct), request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> KeepMySubscription(
        [FromServices] IDormantStudioContext dormantStudio,
        ISender mediator,
        CancellationToken ct)
    {
        SubscriptionResponse result = await mediator.Send(new KeepMySubscriptionCommand(await dormantStudio.RequireStudioIdAsync(ct)), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateBillingPortalSession(
        CreateBillingPortalRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        CreateBillingPortalResult result = await mediator.Send(
            new CreateBillingPortalCommand(request.ReturnUrl), ct);
        return Results.Ok(new { url = result.Url });
    }

    private static async Task<IResult> HandleBillingWebhook(
        HttpRequest httpRequest,
        IConfiguration configuration,
        ISender mediator,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        ILogger logger = loggerFactory.CreateLogger("Stripe.BillingWebhook");
        string payload = await new StreamReader(httpRequest.Body).ReadToEndAsync(ct);
        string signature = httpRequest.Headers["Stripe-Signature"].ToString();
        string secret = configuration["Stripe:WebhookSecretBilling"]!;

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(payload, signature, secret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Invalid Stripe billing webhook signature");
            return Results.Unauthorized();
        }

        logger.LogInformation("Stripe billing webhook received {@EventType}", stripeEvent.Type);

        try
        {
            switch (stripeEvent.Type)
            {
                // Owner completed the hosted Checkout — activate their subscription.
                case "checkout.session.completed" when stripeEvent.Data.Object is Session session:
                    await mediator.Send(new ActivateCheckoutSubscriptionCommand(session.Id, null), ct);
                    break;

                case "invoice.paid" when stripeEvent.Data.Object is Invoice invoice:
                    {
                        string? stripeSubId = invoice.Parent?.SubscriptionDetails?.SubscriptionId;
                        if (stripeSubId is not null)
                        {
                            // Discount composition, the paid-for period and the refund target are resolved in
                            // one shared mapper (also used when recording a brand-new subscription's first invoice).
                            StripeInvoiceInfo info = StripeInvoiceMapper.ToInfo(invoice);

                            await mediator.Send(new HandleInvoicePaidCommand(
                                stripeSubId, info.PeriodEnd, info.InvoiceId, info.AmountPaid, info.DiscountAmount,
                                info.Currency, info.PaidAt, info.PeriodStart, info.PaymentIntentId, stripeEvent.Id), ct);
                        }
                        break;
                    }

                case "customer.subscription.updated" when stripeEvent.Data.Object is Stripe.Subscription sub:
                    {
                        Stripe.SubscriptionItem? item = sub.Items?.Data?.FirstOrDefault();
                        DateTime periodEnd = item?.CurrentPeriodEnd ?? DateTime.UtcNow.AddMonths(1);
                        decimal? recurringDiscountPercent = sub.Discounts?
                            .Select(d => d.Source?.Coupon)
                            .FirstOrDefault(c => c?.Duration == "forever" && c.PercentOff is not null)
                            ?.PercentOff;

                        await mediator.Send(
                            new HandleSubscriptionUpdatedCommand(
                                sub.Id, sub.Status, periodEnd, item?.Price?.Id,
                                item?.Price?.UnitAmount, item?.Price?.Currency, item?.Quantity,
                                recurringDiscountPercent, sub.CancelAtPeriodEnd, stripeEvent.Id), ct);
                        break;
                    }

                case "customer.subscription.deleted" when stripeEvent.Data.Object is Stripe.Subscription sub:
                    await mediator.Send(new HandleSubscriptionDeletedCommand(sub.Id, stripeEvent.Id), ct);
                    break;

                // Yearly-cancellation-refund status transitions (Batch 3a). Stripe has used
                // both event-type strings across API versions for a refund status change —
                // this account's actual configured webhook events could not be verified from
                // this session (no live Stripe Dashboard access), so both are handled
                // defensively; see docs/claude/overnight-prompt-yearly-cancellation-refunds-2026-09-24.md §9.1.
                case "refund.updated" or "charge.refund.updated" when stripeEvent.Data.Object is Refund refund:
                    await mediator.Send(new HandleRefundUpdatedCommand(refund.Id, refund.Status, refund.FailureReason), ct);
                    break;
            }
        }
        catch (Exception ex)
        {
            // Signature is already verified at this point — a processing failure here
            // is our bug, not Stripe's. Returning non-200 would just make Stripe retry
            // the same event for up to 3 days without fixing anything; log and move on.
            logger.LogError(ex, "Failed to process Stripe billing webhook {@EventType}", stripeEvent.Type);
        }

        return Results.Ok();
    }

}
