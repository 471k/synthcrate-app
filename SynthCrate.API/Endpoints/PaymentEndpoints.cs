using Microsoft.AspNetCore.Mvc;
using MediatR;
using SynthCrate.Application.Payments.Commands;
using SynthCrate.Application.Payments.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Dormant payment-provider plumbing only. The template's deposit, cash, split, refund, invoice and
/// client-token endpoints, and the unsigned POK webhook that triggered payment reconciliation, were
/// removed with appointment deposits in the extraction (2026-11-25, Phi).
/// </summary>
public static class PaymentEndpoints
{
    public static void MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/payments")
            .RequireAuthorization();

        group.MapGet("/capabilities",
            GetPaymentCapabilities);

        group.MapPost("/pok/connect",
            ConnectPokAccount).RequireAuthorization("LabelManagerOnly").RequireRateLimiting("billing");

        group.MapGet("/pok/connection",
            GetPokConnectionStatus).RequireAuthorization("LabelManagerOnly").RequireRateLimiting("billing");
    }

    private static async Task<IResult> ConnectPokAccount(
        ConnectPokAccountRequest request,
        [FromServices] IDormantStudioContext dormantStudio,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ConnectPokAccountCommand(await dormantStudio.RequireStudioIdAsync(ct), request), ct);
        return Results.Ok();
    }

    private static async Task<IResult> GetPokConnectionStatus(
        ISender mediator,
        CancellationToken ct)
    {
        PokConnectionStatusResponse result = await mediator.Send(new GetPokConnectionStatusQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPaymentCapabilities(
        ISender mediator,
        CancellationToken ct)
    {
        PaymentCapabilitiesResponse result = await mediator.Send(new GetPaymentCapabilitiesQuery(), ct);
        return Results.Ok(result);
    }
}
