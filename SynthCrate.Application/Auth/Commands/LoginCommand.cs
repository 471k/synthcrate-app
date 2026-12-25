using MediatR;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record LoginCommand(LoginRequest Request) : IRequest<AuthResponse>;

public class LoginHandler(IIdentityService identity, IUserSessionService sessions) : IRequestHandler<LoginCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(LoginCommand command, CancellationToken ct)
    {
        (bool success, Guid userId, string? error) =
            await identity.LoginAsync(command.Request.Email, command.Request.Password);

        if (!success) throw new BusinessRuleViolationException(error ?? "Invalid credentials.");

        return await sessions.SignInAsync(identity, userId, ct);
    }
}
