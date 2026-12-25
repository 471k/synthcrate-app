using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record RegisterOAuthUserCommand(RegisterOAuthUserRequest Request) : IRequest;

/// <summary>
/// Sign-up with a Google or Apple ID token. D51 (AS1, PD112): refused without <c>email_verified: true</c>; the
/// provider login is stored with the new account, so sign-in finds it by the provider's account id from then on.
/// A provider account that already belongs to an account signs in instead (D51-C2). Logs carry the user id only.
/// </summary>
public class RegisterOAuthUserHandler(
    IOAuthTokenValidator validator,
    IIdentityService identity,
    ILogger<RegisterOAuthUserHandler> logger) : IRequestHandler<RegisterOAuthUserCommand>
{
    public const string AlreadyRegisteredMessage = "You already have an account. Sign in instead.";

    public async Task Handle(RegisterOAuthUserCommand command, CancellationToken ct)
    {
        RegisterOAuthUserRequest req = command.Request;

        // D53 (A2): a token the validator refuses answers the generic 422 (OAuthLoginHandler.GenericFailureMessage).
        OAuthUserInfo info = await OAuthLoginHandler.ValidateAsync(validator, req.Provider, req.IdToken, ct);

        if (!info.EmailVerified) throw new BusinessRuleViolationException(OAuthLoginHandler.GenericFailureMessage);

        // The provider account already has a SynthCrate account (whose email may have changed since): a second
        // account for the same person would never be reachable by this provider, so none is created.
        if (await identity.FindUserIdByLoginAsync(req.Provider, info.ProviderUserId, ct) is not null)
            throw new AlreadyRegisteredException(AlreadyRegisteredMessage);
        // D68: nor when the address has one. Identity's own refusal would repeat the address.
        if (await identity.GetUserIdByEmailAsync(info.Email, ct) is not null)
            throw new AlreadyRegisteredException(AlreadyRegisteredMessage);

        // Same as RegisterUserHandler: the template's studio-owner self-registration went with the studios (P2).
        (bool success, Guid userId, string[] errors) =
            await identity.CreateOAuthUserAsync(info.Email, req.Role, info.FirstName);

        if (!success)
        {
            // Two sign-ups at the same moment: the other one won.
            if (await identity.GetUserIdByEmailAsync(info.Email, ct) is not null)
                throw new AlreadyRegisteredException(AlreadyRegisteredMessage);
            throw new BusinessRuleViolationException(string.Join("; ", errors));
        }

        if (!await identity.AddLoginAsync(userId, req.Provider, info.ProviderUserId, ct))
            logger.LogWarning("Could not store the {Provider} login for new user {UserId}", req.Provider, userId);
    }
}
