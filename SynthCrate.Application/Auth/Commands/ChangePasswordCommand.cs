using FluentValidation;
using MediatR;
using SynthCrate.Application.Account;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record ChangePasswordCommand(
    Guid UserId,
    string CurrentPassword,
    string NewPassword) : IRequest;

public class ChangePasswordValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("Must contain at least one uppercase letter.")
            .Matches("[0-9]").WithMessage("Must contain at least one digit.");
        RuleFor(x => x.NewPassword)
            .NotEqual(x => x.CurrentPassword)
            .WithMessage("New password must differ from current password.");
    }
}

/// <summary>
/// Changes the caller's password. D53 (A4): the current password is checked first under the account's lockout (AS10:
/// 5 wrong in 15 minutes lock the account actions for 15 minutes, 429 <c>TOO_MANY_ATTEMPTS</c>), with the same
/// "Incorrect password." as before; then the new one goes through the password policy.
/// D68 (SE5): every other device is signed out, this one stays signed in, and the owner is told by email.
/// </summary>
public class ChangePasswordHandler(
    IIdentityService identity, IAccountProofVerifier proofVerifier, ICurrentUser currentUser, AccountNotices notices)
    : IRequestHandler<ChangePasswordCommand>
{
    public async Task Handle(ChangePasswordCommand command, CancellationToken ct)
    {
        string given = command.CurrentPassword;
        await proofVerifier.ConfirmWithPasswordAsync(
            command.UserId, c => identity.CheckPasswordAsync(command.UserId, given, c), AccountProofVerifier.IncorrectCredentialMessage, ct);

        (bool success, string[] errors) =
            await identity.ChangePasswordAsync(command.UserId, given, command.NewPassword, currentUser.SessionId, ct);

        if (!success)
            throw new BusinessRuleViolationException(string.Join("; ", errors));

        string? email = await identity.GetUserEmailAsync(command.UserId, CancellationToken.None);
        if (email is not null) await notices.PasswordChangedAsync(command.UserId, email);
    }
}
