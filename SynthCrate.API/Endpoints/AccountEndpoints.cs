using MediatR;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Contracts.Requests;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// The caller's own account (risk-areas P1.7). Kept apart from AuthEndpoints, which this run does not touch.
/// Deleting re-confirms the password, so it shares the auth rate limit against guessing.
/// </summary>
public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/account");

        group.MapPost("/delete", DeleteMyAccount)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");
    }

    private static async Task<IResult> DeleteMyAccount(DeleteMyAccountRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new DeleteMyAccountCommand(request), ct);
        return Results.NoContent();
    }
}
