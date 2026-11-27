using MediatR;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record RegisterOAuthUserCommand(RegisterOAuthUserRequest Request) : IRequest;

public class RegisterOAuthUserHandler(
    IOAuthTokenValidator validator,
    IIdentityService identity) : IRequestHandler<RegisterOAuthUserCommand>
{
    public async Task Handle(RegisterOAuthUserCommand command, CancellationToken ct)
    {
        RegisterOAuthUserRequest req = command.Request;

        OAuthUserInfo info = req.Provider switch
        {
            "google" => await validator.ValidateGoogleTokenAsync(req.IdToken, ct),
            "apple" => await validator.ValidateAppleTokenAsync(req.IdToken, ct),
            _ => throw new BusinessRuleViolationException(
                             $"Unsupported OAuth provider: {req.Provider}"),
        };

        // Same as RegisterUserHandler: the template's studio-owner self-registration went with the studios (P2).
        (bool success, Guid userId, string[] errors) =
            await identity.CreateOAuthUserAsync(info.Email, req.Role, info.FirstName);

        if (!success)
            throw new BusinessRuleViolationException(string.Join("; ", errors));

    }
}
