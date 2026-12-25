using FluentValidation;
using MediatR;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record RefreshTokenCommand(RefreshTokenRequest Request) : IRequest<AuthResponse>;

/// <summary>
/// Renews a session (D68, SE2): the refresh token is replaced and a new access token issued. Every refusal is the same
/// 422, which the web client reads as "signed out" (<c>baseQuery.ts</c>).
/// </summary>
public class RefreshTokenHandler(IUserSessionService sessions, IIdentityService identity)
    : IRequestHandler<RefreshTokenCommand, AuthResponse>
{
    public const string RefusedMessage = "Invalid refresh token.";

    public async Task<AuthResponse> Handle(RefreshTokenCommand command, CancellationToken ct)
    {
        RenewedSession? renewed = await sessions.RenewAsync(command.Request.RefreshToken, ct);
        if (renewed is null) throw new BusinessRuleViolationException(RefusedMessage);

        string? accessToken = await identity.CreateAccessTokenAsync(renewed.UserId, renewed.SessionId, ct);
        if (accessToken is null)
        {
            // Blocked or deleted without its sessions having been ended: this one ends now.
            await sessions.EndAsync(renewed.UserId, renewed.SessionId, SessionEndReason.AccountBlocked, ct);
            throw new BusinessRuleViolationException(RefusedMessage);
        }

        return new AuthResponse(accessToken, renewed.RefreshToken);
    }
}

public class RefreshTokenValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenValidator()
    {
        RuleFor(x => x.Request.RefreshToken).NotEmpty();
    }
}
