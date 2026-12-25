using MediatR;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record LoginCommand(LoginRequest Request) : IRequest<AuthResponse>;

/// <summary>
/// Sign-in with email and password. D68 (SE10): wrong passwords are counted here, and not in
/// <see cref="IIdentityService.LoginAsync"/>, which account deletion also uses under its own lockout. A blocked sign-in
/// answers the same for an address without an account and for the right password.
/// </summary>
public class LoginHandler(
    IIdentityService identity, IUserSessionService sessions, ISignInAttempts attempts, AccountNotices notices)
    : IRequestHandler<LoginCommand, AuthResponse>
{
    public static string TooManyTriesMessage(TimeSpan wait)
    {
        int minutes = Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes));
        return $"Too many wrong tries. Wait {minutes} {(minutes == 1 ? "minute" : "minutes")}, or reset your password.";
    }

    public async Task<AuthResponse> Handle(LoginCommand command, CancellationToken ct)
    {
        string email = command.Request.Email;
        TimeSpan? wait = await attempts.BeginAsync(email, ct);
        if (wait is not null) throw new TooManyAttemptsException(TooManyTriesMessage(wait.Value), wait.Value);

        (bool success, Guid userId, string? error) = await identity.LoginAsync(email, command.Request.Password);
        if (!success)
        {
            if (await attempts.FailedAsync(email, ct)) await TellTheOwnerAsync(email, ct);
            throw new BusinessRuleViolationException(error ?? "Invalid credentials.");
        }

        await attempts.SucceededAsync(email, ct);
        return await sessions.SignInAsync(identity, userId, ct);
    }

    private async Task TellTheOwnerAsync(string email, CancellationToken ct)
    {
        Guid? userId = await identity.GetUserIdByEmailAsync(email, ct);
        // Nobody to tell without an account, and a blocked one can't use the reset link the notice offers.
        if (userId is not null && await identity.CanSignInAsync(userId.Value, ct))
            await notices.SignInBlockedAsync(userId.Value, email);
    }
}
