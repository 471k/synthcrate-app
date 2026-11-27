using MediatR;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record LoginCommand(LoginRequest Request) : IRequest<AuthResponse>;

public class LoginHandler(IIdentityService identity) : IRequestHandler<LoginCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(LoginCommand command, CancellationToken ct)
    {
        (bool success, string? accessToken, string? error) =
            await identity.LoginAsync(command.Request.Email, command.Request.Password);

        if (!success) throw new BusinessRuleViolationException(error ?? "Invalid credentials.");

        string refreshToken = await identity.CreateRefreshTokenAsync(command.Request.Email);
        return new AuthResponse(accessToken!, refreshToken);
    }
}
