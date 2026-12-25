using FluentValidation;
using MediatR;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record ResetPasswordCommand(ResetPasswordRequest Request) : IRequest;

/// <summary>
/// Sets a new password with the emailed link. D68: that also signs every device out (SE5) and confirms the address
/// (SE9), wrong passwords counted at sign-in are forgotten (SE10), and the owner is told by email.
/// </summary>
public class ResetPasswordHandler(IIdentityService identity, ISignInAttempts attempts, AccountNotices notices)
    : IRequestHandler<ResetPasswordCommand>
{
    public async Task Handle(ResetPasswordCommand command, CancellationToken ct)
    {
        ResetPasswordRequest req = command.Request;
        (bool success, string[] errors, bool tokenInvalid) =
            await identity.ResetPasswordAsync(req.Email, req.Token, req.NewPassword);

        if (success)
        {
            await attempts.ClearAsync(req.Email, CancellationToken.None);
            Guid? userId = await identity.GetUserIdByEmailAsync(req.Email, CancellationToken.None);
            if (userId is not null) await notices.PasswordChangedAsync(userId.Value, req.Email);
            return;
        }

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
