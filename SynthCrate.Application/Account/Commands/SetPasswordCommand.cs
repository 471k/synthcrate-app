using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Commands;

/// <summary>
/// D51 (PD113): the caller sets a password on their account, which has none (Google or Apple sign-up), confirmed with
/// a fresh Google re-sign-in or the single-use emailed link (action <c>set-password</c>). The account then also signs
/// in with its email and this password; its Google or Apple sign-in keeps working. An account that already has a
/// password is refused: it uses Change password, with its current password. The password is never logged or audited;
/// the audit row records how the request was confirmed.
/// <para>
/// D53 (A1): once the password is set, a notice goes to the account's address ("A password was added to your SynthCrate
/// account. If this wasn't you, contact us."), with no link and no password. A failure to send is logged with the user
/// id and doesn't undo the password.
/// </para>
/// </summary>
public record SetPasswordCommand(SetPasswordRequest Request) : IRequest, IAuditableCommand
{
    // Filled by the handler, read by AuditLogBehavior after it succeeds.
    public Guid UserId { get; set; }

    /// <summary>How the request was confirmed (AS9): <c>google</c> or <c>email-link</c>.</summary>
    public string Method { get; set; } = string.Empty;

    public string AuditAction => "account.password_set";
    public string AuditTargetType => "User";
    public Guid AuditTargetId => UserId;
}

public class SetPasswordHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccountProofVerifier proofVerifier,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    ILogger<SetPasswordHandler> logger)
    : IRequestHandler<SetPasswordCommand>
{
    public const string AlreadyHasPasswordMessage = "Your account already has a password. Use Change password instead.";

    /// <summary>The notice's subject (A1).</summary>
    public const string NoticeSubject = "A password was added to your SynthCrate account";

    public async Task Handle(SetPasswordCommand command, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        command.UserId = userId;

        string? email = await identity.GetUserEmailAsync(userId, ct);
        if (email is null) throw new NotFoundException("User", userId);
        if (await identity.HasPasswordAsync(userId, ct)) throw new BusinessRuleViolationException(AlreadyHasPasswordMessage);

        // The password policy first, so a password the app would refuse doesn't use up a single-use link or nonce.
        string[] policyErrors = await identity.ValidatePasswordAsync(userId, command.Request.NewPassword, ct);
        if (policyErrors.Length > 0) throw new BusinessRuleViolationException(string.Join("; ", policyErrors));

        AccountProof proof = new(null, command.Request.GoogleIdToken, command.Request.ConfirmationToken);
        await proofVerifier.VerifyPasswordlessAsync(userId, email, AccountActions.SetPassword, proof, ct);

        (bool success, string[] errors) = await identity.AddPasswordAsync(userId, command.Request.NewPassword, ct);
        if (!success) throw new BusinessRuleViolationException(string.Join("; ", errors));
        command.Method = proof.Method;

        try
        {
            await notifications.SendEmailAsync(email, NoticeSubject, emailRenderer.RenderPasswordAddedNotice(), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send the sign-in change notice for user {UserId}", userId);
        }
    }
}

public class SetPasswordValidator : AbstractValidator<SetPasswordCommand>
{
    public const string ExactlyOneMessage = "Confirm with Google or with the link we emailed you.";

    public SetPasswordValidator()
    {
        // The house password policy, as ChangePasswordValidator has it.
        RuleFor(x => x.Request.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(200)
            .Matches("[A-Z]").WithMessage("Must contain at least one uppercase letter.")
            .Matches("[0-9]").WithMessage("Must contain at least one digit.");
        RuleFor(x => x.Request)
            .Must(r => new AccountProof(null, r.GoogleIdToken, r.ConfirmationToken).Count == 1)
            .WithMessage(ExactlyOneMessage);
        RuleFor(x => x.Request.GoogleIdToken).MaximumLength(AccountProof.MaxGoogleIdTokenLength);
        RuleFor(x => x.Request.ConfirmationToken).MaximumLength(AccountProof.MaxConfirmationTokenLength);
    }
}
