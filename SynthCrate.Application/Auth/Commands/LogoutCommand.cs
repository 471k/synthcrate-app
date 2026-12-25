using FluentValidation;
using MediatR;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

/// <summary>
/// D68 (SE5): ends the session this refresh token belongs to, so neither it nor its access token works again. Anonymous,
/// because the access token may have expired: the refresh token is the proof. The answer never says whether it was known.
/// </summary>
public record LogoutCommand(LogoutRequest Request) : IRequest;

public class LogoutHandler(IUserSessionService sessions) : IRequestHandler<LogoutCommand>
{
    // Not the request's token: the web client doesn't wait for the answer, and closing the page must still sign out.
    public Task Handle(LogoutCommand command, CancellationToken ct) =>
        sessions.SignOutAsync(command.Request.RefreshToken, CancellationToken.None);
}

public class LogoutValidator : AbstractValidator<LogoutCommand>
{
    public LogoutValidator()
    {
        RuleFor(x => x.Request.RefreshToken).NotEmpty().MaximumLength(200);
    }
}
