using System.Security.Claims;
using MediatR;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/auth");

        group.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/register", Register).AllowAnonymous().RequireRateLimiting("auth");
        // Direct creator sign-up (P2, Phi 2026-11-25): the account and its creator profile, no studio.
        group.MapPost("/register/creator", RegisterCreator).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/oauth/login", OAuthLogin).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/oauth/register", OAuthRegister).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/forgot-password", ForgotPassword).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/reset-password", ResetPassword).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/refresh", Refresh).AllowAnonymous().RequireRateLimiting("auth");
        // D68 (SE5): anonymous, because the access token may have expired; the refresh token is the proof.
        group.MapPost("/logout", Logout).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPatch("/change-password", ChangePassword).RequireAuthorization("ListenerAndAbove");
        // D53 (A4): the auth limiter too, beside the per-account lockout on a wrong password.
        group.MapPost("/change-email", RequestChangeEmail).RequireAuthorization("ListenerAndAbove").RequireRateLimiting("auth");
        group.MapGet("/confirm-change-email", ConfirmChangeEmail).AllowAnonymous().RequireRateLimiting("auth");
        group.MapGet("/verify-email", VerifyEmail).AllowAnonymous().RequireRateLimiting("auth");
        group.MapPost("/resend-verification", ResendVerification).RequireAuthorization("ListenerAndAbove").RequireRateLimiting("resend-verification");

    }

    private static async Task<IResult> Login(
        LoginRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        AuthResponse response = await mediator.Send(new LoginCommand(request), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> Register(
        RegisterUserRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new RegisterUserCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RegisterCreator(
        RegisterCreatorRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new RegisterCreatorCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> OAuthLogin(
        OAuthLoginRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        AuthResponse response = await mediator.Send(new OAuthLoginCommand(request), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> OAuthRegister(
        RegisterOAuthUserRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new RegisterOAuthUserCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ForgotPassword(
        ForgotPasswordRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ForgotPasswordCommand(request), ct);
        // Identical response regardless of whether the account exists — prevents
        // user enumeration. The reset token itself is only ever emailed, never returned.
        return Results.Ok(new { message = "If an account with that email exists, a password reset link has been sent." });
    }

    private static async Task<IResult> ResetPassword(
        ResetPasswordRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ResetPasswordCommand(request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Refresh(
        RefreshTokenRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        AuthResponse response = await mediator.Send(new RefreshTokenCommand(request), ct);
        return Results.Ok(response);
    }

    private static async Task<IResult> Logout(
        LogoutRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new LogoutCommand(request), ct);
        // The same answer whether or not the token was known.
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(
        ChangePasswordRequest body,
        ClaimsPrincipal user,
        ISender mediator,
        CancellationToken ct)
    {
        Guid userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await mediator.Send(new ChangePasswordCommand(userId, body.CurrentPassword, body.NewPassword), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RequestChangeEmail(
        RequestChangeEmailRequest body,
        ClaimsPrincipal user,
        ISender mediator,
        CancellationToken ct)
    {
        Guid userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await mediator.Send(
            new RequestChangeEmailCommand(userId, body.CurrentPassword, body.NewEmail, body.GoogleIdToken, body.ConfirmationToken), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ConfirmChangeEmail(
        Guid userId,
        string newEmail,
        string token,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ConfirmChangeEmailCommand(userId, newEmail, token), ct);
        return Results.Redirect("/login?email-changed=true");
    }

    private static async Task<IResult> VerifyEmail(
        Guid userId,
        string token,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new ConfirmEmailCommand(userId, token), ct);
        return Results.Redirect("/login?verified=true");
    }

    private static async Task<IResult> ResendVerification(
        ClaimsPrincipal user,
        ISender mediator,
        CancellationToken ct)
    {
        Guid userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await mediator.Send(new ResendVerificationEmailCommand(userId), ct);
        return Results.NoContent();
    }

}
