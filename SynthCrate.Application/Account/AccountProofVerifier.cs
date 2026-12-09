using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account;

/// <summary>
/// What a request confirms an account action with (AS5, AS6, PD113): the password, a fresh Google ID token, or the
/// token of an emailed link. A validator makes sure exactly one is present.
/// </summary>
public record AccountProof(string? Password, string? GoogleIdToken, string? ConfirmationToken)
{
    public const string PasswordMethod = "password";
    public const string GoogleMethod = "google";
    public const string EmailLinkMethod = "email-link";

    public const string ExactlyOneMessage = "Confirm with one of: your password, Google, or the link we emailed you.";

    /// <summary>A Google ID token is about 1,200 characters; anything far longer isn't one.</summary>
    public const int MaxGoogleIdTokenLength = 4096;

    /// <summary>An emailed link's token is under 200 characters; <see cref="AccountActionLinkTokens.Verify"/> refuses more than 512.</summary>
    public const int MaxConfirmationTokenLength = 512;

    /// <summary>How many of the three were sent. An empty string counts as not sent.</summary>
    public int Count =>
        (string.IsNullOrEmpty(Password) ? 0 : 1)
        + (string.IsNullOrEmpty(GoogleIdToken) ? 0 : 1)
        + (string.IsNullOrEmpty(ConfirmationToken) ? 0 : 1);

    /// <summary>The method's name for the audit log (AS9): <c>password</c>, <c>google</c> or <c>email-link</c>. Never the proof itself.</summary>
    public string Method =>
        !string.IsNullOrEmpty(Password) ? PasswordMethod
        : !string.IsNullOrEmpty(GoogleIdToken) ? GoogleMethod
        : EmailLinkMethod;
}

/// <summary>
/// D51 (AS3, AS4, AS10): checks the proof an account <b>without a password</b> confirms an account action with.
/// Accounts with a password never come here: they confirm with their password (AS2), through
/// <see cref="ConfirmWithPasswordAsync"/>, which shares the same lockout since D53 (A4).
/// <para>
/// A Google ID token holds only when all of these are true: it validates (signature, issuer, audience, lifetime); its
/// email is verified; it is from the account's Google account (below); it was issued in the last 5 minutes; and its
/// nonce is one this app issued to this user for this action and hasn't been used (it is used up here, last, in one
/// atomic step).
/// </para>
/// <para>
/// Whose Google account it is (PD117, AD1) goes by the stored Google account id, which never changes, not by the
/// email, which can: a token from the Google account stored for the account holds whatever email it carries (the
/// account may have changed its SynthCrate email since; PD112); a token from another Google account than the stored
/// one is refused, even with the account's email; and for an account with no Google login stored yet, the token's
/// email must be the account's.
/// </para>
/// <para>
/// Every failure answers the same 422 and message, whichever check failed, and counts toward the lockout. A genuine
/// link that belongs to another account answers 404. Logs carry the user id, the action and the method name only.
/// </para>
/// <para>
/// A Google token that holds for an account with no stored Google login stores that login (AC3: the same linking a
/// Google sign-in matched by verified email does), so the account still signs in with Google after its email changes.
/// </para>
/// </summary>
public interface IAccountProofVerifier
{
    /// <summary>
    /// Returns when the proof holds. Otherwise throws: <see cref="TooManyAttemptsException"/> (429) while locked out,
    /// <see cref="NotFoundException"/> (404) for another account's link, <see cref="BusinessRuleViolationException"/>
    /// (422, <see cref="AccountProofVerifier.FailureMessage"/>) for everything else.
    /// </summary>
    Task VerifyPasswordlessAsync(Guid userId, string accountEmail, string action, AccountProof proof, CancellationToken ct);

    /// <summary>
    /// D53 (A4): an account <b>with a password</b> confirms an account action (delete the account, change its email,
    /// change its password) with it, under the same per-account lockout as AS10: while locked out it throws
    /// <see cref="TooManyAttemptsException"/> (429) without checking anything; a wrong password counts one failure
    /// (the fifth within 15 minutes locks the account's actions for 15 minutes) and throws
    /// <see cref="BusinessRuleViolationException"/> (422) with <paramref name="refusalMessage"/>, the action's own
    /// sentence; a right one clears the count. Ordinary sign-in doesn't come here: it keeps its own rate limit.
    /// </summary>
    /// <param name="userId">The signed-in account.</param>
    /// <param name="holds">Checks the password the request sent; true when it is the account's.</param>
    /// <param name="refusalMessage">The 422's message when it isn't.</param>
    /// <param name="ct">Cancellation.</param>
    Task ConfirmWithPasswordAsync(Guid userId, Func<CancellationToken, Task<bool>> holds, string refusalMessage, CancellationToken ct);
}

/// <inheritdoc cref="IAccountProofVerifier"/>
public class AccountProofVerifier(
    IIdentityService identity,
    IOAuthTokenValidator validator,
    IReauthProofService proofs,
    TimeProvider clock,
    ILogger<AccountProofVerifier> logger) : IAccountProofVerifier
{
    public const string FailureMessage = "We couldn't confirm it's you. Try again.";
    public const string LockedOutMessage = "Too many attempts. Try again in 15 minutes.";

    /// <summary>An account that has a password confirms with it, never with Google or an emailed link (AS2).</summary>
    public const string PasswordRequiredMessage = "Enter your password to confirm.";

    /// <summary>
    /// D53 (A4): the sentence for a wrong current password on change email and change password, as the identity service
    /// worded it before. (Named without "password": CodeQL treats such names as secrets wherever they flow.)
    /// </summary>
    public const string IncorrectCredentialMessage = "Incorrect password.";

    public const string GoogleProvider = "google";

    /// <summary>A Google ID token older than this is refused (AS3).</summary>
    public static readonly TimeSpan MaxTokenAge = TimeSpan.FromMinutes(5);

    /// <summary>How far in the future an ID token's issue time may be (Google's clock and ours drift a little).</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(1);

    public async Task VerifyPasswordlessAsync(
        Guid userId, string accountEmail, string action, AccountProof proof, CancellationToken ct)
    {
        TimeSpan? lockedFor = await proofs.LockoutRemainingAsync(userId, ct);
        if (lockedFor is not null) throw new TooManyAttemptsException(LockedOutMessage, lockedFor.Value);

        bool holds = false;
        bool otherUsersLink = false;
        if (!string.IsNullOrEmpty(proof.GoogleIdToken))
        {
            holds = await GoogleTokenHoldsAsync(userId, accountEmail, action, proof.GoogleIdToken, ct);
        }
        else if (!string.IsNullOrEmpty(proof.ConfirmationToken))
        {
            ActionLinkOutcome outcome = await proofs.ConsumeActionLinkAsync(userId, action, proof.ConfirmationToken, ct);
            holds = outcome == ActionLinkOutcome.Confirmed;
            otherUsersLink = outcome == ActionLinkOutcome.OtherUser;
        }
        // A password can't confirm anything for an account that has none: it falls through as a failure.

        if (holds)
        {
            await proofs.ClearFailuresAsync(userId, ct);
            return;
        }

        await proofs.RecordFailureAsync(userId, ct);
        logger.LogWarning(
            "Account action {AccountAction} was not confirmed for user {UserId} (method {ProofMethod})",
            action, userId, proof.Method);
        if (otherUsersLink) throw new NotFoundException("Confirmation link", "this account");
        throw new BusinessRuleViolationException(FailureMessage);
    }

    public async Task ConfirmWithPasswordAsync(
        Guid userId, Func<CancellationToken, Task<bool>> holds, string refusalMessage, CancellationToken ct)
    {
        TimeSpan? lockedFor = await proofs.LockoutRemainingAsync(userId, ct);
        if (lockedFor is not null) throw new TooManyAttemptsException(LockedOutMessage, lockedFor.Value);

        if (await holds(ct))
        {
            await proofs.ClearFailuresAsync(userId, ct);
            return;
        }

        await proofs.RecordFailureAsync(userId, ct);
        // The user id only: nothing the request sent, and no name that reads as a secret (CodeQL goes by names).
        logger.LogWarning("An account action was not confirmed for user {UserId} (wrong current credential)", userId);
        throw new BusinessRuleViolationException(refusalMessage);
    }

    private async Task<bool> GoogleTokenHoldsAsync(
        Guid userId, string accountEmail, string action, string idToken, CancellationToken ct)
    {
        OAuthUserInfo info;
        try
        {
            info = await validator.ValidateGoogleTokenAsync(idToken, ct);
        }
        catch (InvalidOperationException)
        {
            // Bad signature, wrong audience or issuer, expired: the validator logged the reason without the token.
            return false;
        }

        if (!info.EmailVerified) return false;

        // PD117 (AD1): the stored Google account id decides. The same Google account as the stored one needs no email
        // match; another one is refused; with none stored yet, the token's email must be the account's.
        ExternalLoginMatch match = await identity.GetLoginMatchAsync(userId, GoogleProvider, info.ProviderUserId, ct);
        if (match == ExternalLoginMatch.Different) return false;
        if (match == ExternalLoginMatch.None
            && !string.Equals(info.Email, accountEmail, StringComparison.OrdinalIgnoreCase)) return false;

        if (info.IssuedAt is null) return false;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        if (now - info.IssuedAt.Value > MaxTokenAge || info.IssuedAt.Value - now > MaxClockSkew) return false;

        // Last, and atomic: a token that passed everything else is accepted once.
        if (string.IsNullOrEmpty(info.Nonce)) return false;
        if (!await proofs.ConsumeNonceAsync(userId, action, info.Nonce, ct)) return false;

        if (match == ExternalLoginMatch.None
            && !await identity.AddLoginAsync(userId, GoogleProvider, info.ProviderUserId, ct))
            logger.LogWarning("Could not store the {Provider} login for user {UserId}", GoogleProvider, userId);
        return true;
    }
}
