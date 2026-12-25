using MediatR;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Account.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// The caller's own account (risk-areas P1.7). Kept apart from AuthEndpoints, which this run does not touch.
/// Deleting re-confirms the password, so it shares the auth rate limit against guessing.
/// <para>
/// D51 (AS3, AS4, AS7): the account's own details, and the two ways an account without a password confirms an account
/// action (a Google re-sign-in nonce, an emailed single-use link). Every route is <c>ListenerAndAbove</c> and acts on
/// the current user only: no route or body names a user.
/// </para>
/// </summary>
public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/account");

        group.MapPost("/delete", DeleteMyAccount)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");

        group.MapGet("/me", GetMyAccount)
             .RequireAuthorization("ListenerAndAbove");

        group.MapPost("/reauth/nonce", IssueReauthNonce)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");

        // Also limited to 3 per user per hour, inside the handler (AS4).
        group.MapPost("/action-links", RequestAccountActionLink)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");

        // D68 (SE6): the caller's own signed-in devices.
        group.MapGet("/sessions", GetMySessions)
             .RequireAuthorization("ListenerAndAbove");
        group.MapDelete("/sessions/{id:guid}", EndMySession)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");
        group.MapPost("/sessions/end-others", EndMyOtherSessions)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");

        // PD113: only for an account without a password, confirmed with Google or the emailed link.
        group.MapPost("/set-password", SetPassword)
             .RequireAuthorization("ListenerAndAbove")
             .RequireRateLimiting("auth");
    }

    private static async Task<IResult> SetPassword(SetPasswordRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new SetPasswordCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetMyAccount(ISender mediator, CancellationToken ct)
    {
        MyAccountResponse response = await mediator.Send(new GetMyAccountQuery(), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> GetMySessions(ISender mediator, CancellationToken ct)
    {
        IReadOnlyList<MySessionResponse> response = await mediator.Send(new GetMySessionsQuery(), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> EndMySession(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new EndMySessionCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> EndMyOtherSessions(ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new EndMyOtherSessionsCommand(), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> IssueReauthNonce(ReauthNonceRequest request, ISender mediator, CancellationToken ct)
    {
        ReauthNonceResponse response = await mediator.Send(new IssueReauthNonceCommand(request.Action), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> RequestAccountActionLink(AccountActionLinkRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RequestAccountActionLinkCommand(request.Action), ct);
        // The same answer whether or not mail went out (AS4).
        return Results.Accepted();
    }

    private static async Task<IResult> DeleteMyAccount(DeleteMyAccountRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new DeleteMyAccountCommand(request), ct);
        return Results.NoContent();
    }
}
