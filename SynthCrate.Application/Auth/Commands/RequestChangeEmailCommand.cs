using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Account;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

/// <summary>
/// Asks to change the account's email. D51 (AS6): an account with a password confirms with it, as before (same check,
/// same messages); an account without one confirms with a fresh Google re-sign-in or the single-use emailed link
/// (<see cref="IAccountProofVerifier"/>, action <c>change-email</c>). Either way the new address then gets the
/// confirmation mail, and nothing changes until its link is opened. The audit row records how the request was
/// confirmed, never the proof or either address.
/// </summary>
public record RequestChangeEmailCommand(
    Guid UserId,
    string? CurrentPassword,
    string NewEmail,
    string? GoogleIdToken = null,
    string? ConfirmationToken = null) : IRequest, IAuditableCommand
{
    /// <summary>How the request was confirmed (AS9): <c>password</c>, <c>google</c> or <c>email-link</c>. Filled by the handler.</summary>
    public string Method { get; set; } = string.Empty;

    public string AuditAction => "account.email_change_requested";
    public string AuditTargetType => "User";
    public Guid AuditTargetId => UserId;
}

public class RequestChangeEmailValidator : AbstractValidator<RequestChangeEmailCommand>
{
    public RequestChangeEmailValidator()
    {
        RuleFor(x => x)
            .Must(c => new AccountProof(c.CurrentPassword, c.GoogleIdToken, c.ConfirmationToken).Count == 1)
            .OverridePropertyName("CurrentPassword")
            .WithMessage(AccountProof.ExactlyOneMessage);
        RuleFor(x => x.CurrentPassword).MaximumLength(200);
        RuleFor(x => x.GoogleIdToken).MaximumLength(AccountProof.MaxGoogleIdTokenLength);
        RuleFor(x => x.ConfirmationToken).MaximumLength(AccountProof.MaxConfirmationTokenLength);
        RuleFor(x => x.NewEmail).NotEmpty().EmailAddress();
    }
}

public class RequestChangeEmailHandler(
    IIdentityService identity,
    IAccountProofVerifier proofVerifier,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    IAppSettings appSettings,
    ILogger<RequestChangeEmailHandler> logger)
    : IRequestHandler<RequestChangeEmailCommand>
{
    public const string SameEmailMessage = "New email must be different from your current email.";

    /// <summary>
    /// D51-C5: an account with no password and no stored Google or Apple login (created before D51 and not signed in
    /// since) would have no way to sign in once its email changed. It signs in with Google again (which stores the
    /// login), confirms with Google here (the same), or sets a password first.
    /// </summary>
    public const string NoSignInMethodMessage =
        "Before changing your email, confirm with Google or set a password. Otherwise you couldn't sign in afterwards.";

    public async Task Handle(RequestChangeEmailCommand command, CancellationToken ct)
    {
        (bool success, string? token, string[] errors, bool emailTaken) =
            await identity.HasPasswordAsync(command.UserId, ct)
                ? await WithPasswordAsync(command, ct)
                : await WithoutPasswordAsync(command, ct);

        if (!success)
        {
            if (emailTaken)
                throw new ConflictException(errors.Length > 0 ? errors[0] : "That email is already in use.");
            throw new BusinessRuleViolationException(
                errors.Length > 0 ? string.Join("; ", errors) : "Could not start email change.");
        }

        try
        {
            string confirmUrl = $"{appSettings.BaseUrl}/confirm-change-email" +
                $"?userId={command.UserId}&newEmail={Uri.EscapeDataString(command.NewEmail)}&token={Uri.EscapeDataString(token!)}";
            string body = emailRenderer.RenderChangeEmailConfirmation(confirmUrl);

            // Sent to the NEW address only, never the old one — this both proves the
            // requester controls that inbox and stops a hijacked session from silently
            // redirecting the account to an address the real owner never sees.
            await notifications.SendEmailAsync(
                command.NewEmail, "Confirm your new SynthCrate email", body, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send change-email confirmation for user {@UserId}", command.UserId);
            throw new ServiceUnavailableException("Could not send the confirmation email. Please try again.");
        }
    }

    /// <summary>The flow as it was before D51: the identity service checks the password, then the new address.</summary>
    private async Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> WithPasswordAsync(
        RequestChangeEmailCommand command, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(command.CurrentPassword))
            throw new BusinessRuleViolationException(AccountProofVerifier.PasswordRequiredMessage);
        // D53 (A4): the password is checked under the account's lockout (AS10) first, with the same message as before.
        string given = command.CurrentPassword;
        await proofVerifier.ConfirmWithPasswordAsync(
            command.UserId, c => identity.CheckPasswordAsync(command.UserId, given, c), AccountProofVerifier.IncorrectCredentialMessage, ct);
        command.Method = AccountProof.PasswordMethod;
        return await identity.GenerateChangeEmailTokenAsync(command.UserId, given, command.NewEmail, ct);
    }

    private async Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> WithoutPasswordAsync(
        RequestChangeEmailCommand command, CancellationToken ct)
    {
        string? email = await identity.GetUserEmailAsync(command.UserId, ct);
        if (email is null) throw new NotFoundException("User", command.UserId);

        AccountProof proof = new(command.CurrentPassword, command.GoogleIdToken, command.ConfirmationToken);

        // Both checked before the proof, so a request that can't go through doesn't use up a single-use link or nonce.
        // Neither says anything the signed-in person doesn't know about their own account.
        if (string.Equals(email, command.NewEmail, StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleViolationException(SameEmailMessage);
        if (proof.Method != AccountProof.GoogleMethod
            && (await identity.GetLoginProvidersAsync(command.UserId, ct)).Count == 0)
            throw new BusinessRuleViolationException(NoSignInMethodMessage);

        await proofVerifier.VerifyPasswordlessAsync(command.UserId, email, AccountActions.ChangeEmail, proof, ct);
        command.Method = proof.Method;
        // Whether the new address is taken is answered only after the proof held.
        return await identity.GenerateChangeEmailTokenForPasswordlessAsync(command.UserId, command.NewEmail, ct);
    }
}
