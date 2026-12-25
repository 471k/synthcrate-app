using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Sessions;

/// <summary>The last step of every way to sign in (D68, SE1): a new session, and an access token that names it.</summary>
internal static class SessionStart
{
    public static async Task<AuthResponse> SignInAsync(
        this IUserSessionService sessions, IIdentityService identity, Guid userId, CancellationToken ct)
    {
        StartedSession session = await sessions.StartAsync(userId, ct);
        string? accessToken = await identity.CreateAccessTokenAsync(userId, session.SessionId, ct);
        if (accessToken is not null) return new AuthResponse(accessToken, session.RefreshToken);

        // The account was deleted or blocked between the caller's check and here.
        await sessions.EndAsync(userId, session.SessionId, SessionEndReason.AccountBlocked, ct);
        throw new BusinessRuleViolationException("Invalid credentials.");
    }
}
