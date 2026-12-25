using MediatR;
using SynthCrate.Application.Help.Commands;
using SynthCrate.Application.Onboarding.Commands;
using SynthCrate.Application.Onboarding.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class HelpEndpoints
{
    public static void MapHelpEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/help/search-log", LogHelpSearch)
            .RequireAuthorization("ListenerAndAbove")
            .RequireRateLimiting("help-search-log");

        app.MapGet("/api/v1/onboarding/tour-status", GetOnboardingTourStatus)
            .RequireAuthorization("ListenerAndAbove");
        app.MapPost("/api/v1/onboarding/tour-complete", MarkOnboardingTourComplete)
            .RequireAuthorization("ListenerAndAbove");
    }

    private static async Task<IResult> LogHelpSearch(
        LogHelpSearchRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new LogHelpSearchCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetOnboardingTourStatus(
        string role,
        ISender mediator,
        CancellationToken ct)
    {
        OnboardingTourStatusResponse result =
            await mediator.Send(new GetOnboardingTourStatusQuery(role), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> MarkOnboardingTourComplete(
        MarkOnboardingTourCompleteRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new MarkOnboardingTourCompleteCommand(request), ct);
        return Results.NoContent();
    }
}
