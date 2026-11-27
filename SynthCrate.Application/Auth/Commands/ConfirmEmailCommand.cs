using MediatR;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record ConfirmEmailCommand(Guid UserId, string Token) : IRequest;

public class ConfirmEmailHandler(IIdentityService identity)
    : IRequestHandler<ConfirmEmailCommand>
{
    public async Task Handle(ConfirmEmailCommand command, CancellationToken ct)
    {
        (bool success, string[] errors) =
            await identity.ConfirmEmailAsync(command.UserId, command.Token, ct);

        if (!success)
            throw new BusinessRuleViolationException(string.Join("; ", errors));
    }
}
