using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record OAuthLoginCommand(OAuthLoginRequest Request) : IRequest<AuthResponse>;

/// <summary>
/// Sign-in with a Google or Apple ID token. D51 (AS1, PD112, AC3):
/// <list type="bullet">
/// <item>The token's email is trusted only with <c>email_verified: true</c>; without it the sign-in is refused.</item>
/// <item>The account is found by its stored provider login (the provider's account id) first, so it still signs in
/// after its SynthCrate email changed; otherwise by the verified email, and the login is then stored.</item>
/// <item>An account already linked to another account of the same provider is refused.</item>
/// </list>
/// Logs carry the user id only: never the email, the token or the provider's account id.
/// </summary>
public class OAuthLoginHandler(
    IOAuthTokenValidator validator,
    IIdentityService identity,
    IUserSessionService sessions,
    ILogger<OAuthLoginHandler> logger) : IRequestHandler<OAuthLoginCommand, AuthResponse>
{
    /// <summary>One message for every refusal that must not say which check failed (AS1, AC3).</summary>
    public const string GenericFailureMessage = "We couldn't sign you in with that account. Try again, or sign in another way.";

    public const string NoAccountMessage = "No account found with this email. Please register first.";

    public async Task<AuthResponse> Handle(OAuthLoginCommand command, CancellationToken ct)
    {
        string provider = command.Request.Provider;
        OAuthUserInfo info = await ValidateAsync(validator, provider, command.Request.IdToken, ct);

        if (!info.EmailVerified) throw new BusinessRuleViolationException(GenericFailureMessage);

        Guid? userId = await identity.FindUserIdByLoginAsync(provider, info.ProviderUserId, ct);
        bool storeLogin = false;
        if (userId is null)
        {
            userId = await identity.GetUserIdByEmailAsync(info.Email, ct);
            if (userId is null) throw new BusinessRuleViolationException(NoAccountMessage);

            ExternalLoginMatch match = await identity.GetLoginMatchAsync(userId.Value, provider, info.ProviderUserId, ct);
            if (match == ExternalLoginMatch.Different)
            {
                logger.LogWarning(
                    "OAuth sign-in refused for user {UserId}: the account is linked to another {Provider} account",
                    userId.Value, provider);
                throw new BusinessRuleViolationException(GenericFailureMessage);
            }
            storeLogin = match == ExternalLoginMatch.None;
        }

        // A locked-out account (e.g. after erasure) can't sign in with a provider either.
        if (!await identity.CanSignInAsync(userId.Value, ct)) throw new BusinessRuleViolationException(NoAccountMessage);

        // Only for an account that may sign in (AC3), so a locked-out one gains no login.
        if (storeLogin && !await identity.AddLoginAsync(userId.Value, provider, info.ProviderUserId, ct))
            logger.LogWarning("Could not store the {Provider} login for user {UserId}", provider, userId.Value);

        return await sessions.SignInAsync(identity, userId.Value, ct);
    }

    /// <summary>
    /// The provider's validator on the ID token. D53 (A2): a token it refuses (bad signature, wrong audience or issuer,
    /// expired, malformed: <see cref="InvalidOperationException"/>, logged by the validator without the token) answers
    /// the generic 422, not 500, at sign-in and at sign-up alike.
    /// </summary>
    internal static async Task<OAuthUserInfo> ValidateAsync(
        IOAuthTokenValidator validator, string provider, string idToken, CancellationToken ct)
    {
        try
        {
            return provider switch
            {
                "google" => await validator.ValidateGoogleTokenAsync(idToken, ct),
                "apple" => await validator.ValidateAppleTokenAsync(idToken, ct),
                _ => throw new BusinessRuleViolationException($"Unsupported OAuth provider: {provider}"),
            };
        }
        catch (InvalidOperationException)
        {
            throw new BusinessRuleViolationException(GenericFailureMessage);
        }
    }
}
