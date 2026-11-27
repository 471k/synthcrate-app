using FluentValidation;
using MediatR;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record ResetPasswordCommand(ResetPasswordRequest Request) : IRequest;

public class ResetPasswordHandler(IIdentityService identity)
    : IRequestHandler<ResetPasswordCommand>
{
    public async Task Handle(ResetPasswordCommand command, CancellationToken ct)
    {
        ResetPasswordRequest req = command.Request;
        (bool success, string[] errors, bool tokenInvalid) =
            await identity.ResetPasswordAsync(req.Email, req.Token, req.NewPassword);

        if (success)
            return;

        if (tokenInvalid)
            throw new PasswordResetTokenInvalidException();

        throw new BusinessRuleViolationException(
            errors.Length > 0 ? string.Join(" ", errors) : "Password reset failed.");
    }
}

public class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Request.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Request.Token).NotEmpty();
        RuleFor(x => x.Request.NewPassword).NotEmpty().MinimumLength(8);
    }
}
