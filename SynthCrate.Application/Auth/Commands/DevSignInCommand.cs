using FluentValidation;
using MediatR;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

/// <summary>
/// Local dev sign-in (dev auto sign-in, Phi 2026-11-29): issues a normal access and refresh token for the seeded demo
/// account of the requested role, with no password, so a local build can open already signed in. The endpoint is
/// mapped only in the Development environment with DevAuth:Enabled (DevAuthEndpoints.IsAllowed), and the demo accounts
/// exist only where Seeding:Enabled ran. The tokens are the ordinary ones, so RBAC and the ownership guards apply as
/// for any sign-in.
/// </summary>
public record DevSignInCommand(DevSignInRequest Request) : IRequest<AuthResponse>;

public class DevSignInHandler(IIdentityService identity, IUserSessionService sessions) : IRequestHandler<DevSignInCommand, AuthResponse>
{
    public const string MissingAccountMessage =
        "The demo account for this role does not exist. Start the API with demo seeding on (the run skill's start.sh).";

    public async Task<AuthResponse> Handle(DevSignInCommand command, CancellationToken ct)
    {
        string email = DevAccounts.EmailByRole[command.Request.Role];

        Guid? userId = await identity.GetUserIdByEmailAsync(email, ct);
        if (userId is null || !await identity.CanSignInAsync(userId.Value, ct))
            throw new BusinessRuleViolationException(MissingAccountMessage);

        return await sessions.SignInAsync(identity, userId.Value, ct);
    }
}

public class DevSignInValidator : AbstractValidator<DevSignInCommand>
{
    public DevSignInValidator()
    {
        RuleFor(x => x.Request.Role)
            .NotEmpty()
            .Must(role => role is not null && DevAccounts.EmailByRole.ContainsKey(role))
            .WithMessage("Role must be listener, creator or admin.");
    }
}
