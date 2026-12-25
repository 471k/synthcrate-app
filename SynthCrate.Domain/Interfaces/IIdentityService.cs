namespace SynthCrate.Domain.Interfaces;

/// <summary>How a provider account compares with the one stored for a SynthCrate account (D51, PD112, AC3).</summary>
public enum ExternalLoginMatch
{
    /// <summary>The account has no login stored for that provider.</summary>
    None,

    /// <summary>The account's stored login for that provider is this provider account.</summary>
    Same,

    /// <summary>The account is linked to another account of that provider.</summary>
    Different,
}

public interface IIdentityService
{
    /// <summary>Creates an Identity user in <paramref name="role"/>, with the given name as a claim when provided.</summary>
    Task<(bool Success, Guid UserId, string[] Errors)> CreateUserAsync(string email, string password, string role, string? firstName = null);

    /// <summary>
    /// Disables login for a user (account-erasure): locks the account out indefinitely and ends all its
    /// sessions so no existing or new session can authenticate. Idempotent; a no-op if no
    /// such user exists.
    /// </summary>
    Task DisableLoginAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Reverses DisableLoginAsync: clears the account lockout so the user can sign in again.
    /// Does not bring a session back — the user must sign in fresh with their password. No-op
    /// if no such user exists or the account was never locked out.
    /// </summary>
    Task EnableLoginAsync(Guid userId, CancellationToken ct);

    /// <summary>Permanently deletes the Identity user (used by the retention hard-purge). No-op if absent.</summary>
    Task DeleteUserAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Whether this email and password sign in: the account exists, isn't locked out, and the password is right.
    /// Starts no session and issues nothing (D68): the caller does, with <see cref="IUserSessionService"/>.
    /// </summary>
    Task<(bool Success, Guid UserId, string? Error)> LoginAsync(string email, string password);

    /// <summary>Whether the account exists and isn't locked out. For a caller that has verified the person another way.</summary>
    Task<bool> CanSignInAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// D68 (SE4): an access token for this session of this user, with the session's id as its <c>sid</c> claim. Null when
    /// the account no longer exists or is locked out.
    /// </summary>
    Task<string?> CreateAccessTokenAsync(Guid userId, Guid sessionId, CancellationToken ct);

    Task<(bool Success, string? Token, string? Error)> GeneratePasswordResetTokenAsync(string email);
    /// <summary>
    /// <paramref name="TokenInvalid"/> is true when the failure is due to the reset
    /// token itself (missing user, malformed, or expired) rather than the new
    /// password failing policy — ASP.NET Core Identity's token provider does not
    /// distinguish "expired" from "malformed", so both surface the same flag.
    /// A reset also confirms the email address, which the link proves (D68, SE9), and ends every session (SE5), or
    /// changes nothing.
    /// </summary>
    Task<(bool Success, string[] Errors, bool TokenInvalid)> ResetPasswordAsync(string email, string token, string newPassword);

    /// <summary>
    /// Changes the password and ends every session except <paramref name="keepSessionId"/> (D68, SE5), or neither.
    /// </summary>
    Task<(bool Success, string[] Errors)> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, Guid? keepSessionId, CancellationToken ct);

    Task<string> GenerateEmailConfirmationTokenAsync(Guid userId);
    Task<(bool Success, string[] Errors)> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct);
    Task<bool> IsEmailConfirmedAsync(Guid userId, CancellationToken ct);
    Task<string?> GetUserEmailAsync(Guid userId, CancellationToken ct);
    /// <summary>The account with exactly this address, or null (D68, PD210).</summary>
    Task<Guid?> FindUserIdAsync(string email, CancellationToken ct);

    /// <summary>
    /// Returns the Identity roles held by the given user (e.g. "label_manager", "creator", "listener",
    /// "admin"). Empty if no such user exists. This app's own flows only ever assign a user
    /// one role, but Identity itself does not prevent more than one, so callers should not
    /// assume a single-element result.
    /// </summary>
    Task<IReadOnlyList<string>> GetUserRolesAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Returns the user's given-name Identity claim (set at registration when provided),
    /// or null if no account exists for the email or no such claim was ever set.
    /// </summary>
    Task<string?> GetUserDisplayNameAsync(string email, CancellationToken ct);

    /// <summary>
    /// The given-name claim of each account that still exists, keyed by user id. An id with no account
    /// (deleted) has no key; an account with no given name maps to null. One read for the accounts, then
    /// one claims read per account found, so callers pass a page's distinct ids, not a table.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string?>> GetAccountGivenNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>
    /// Replaces (or adds) the user's given-name Identity claim — the name the header shows,
    /// baked into the JWT at login/refresh. No-op if the account does not exist. Callers decide
    /// WHEN it is appropriate: it renames the login identity shared by every role the person holds.
    /// </summary>
    Task SetUserGivenNameAsync(Guid userId, string givenName, CancellationToken ct);

    /// <summary>
    /// D68 (SE7): gives an account whose email was never confirmed to the person who has just proved the address with
    /// this provider. In one transaction: the password and every stored provider login go, this provider's login is
    /// stored, the email is confirmed, every session ends, older emailed links stop working (new security stamp) and an
    /// audit row is written. The profile stays. The caller has checked the provider's token and that the account may
    /// sign in.
    /// <para>
    /// False, and nothing changed, when the account is gone, already confirmed, or was changed by another request at
    /// the same moment.
    /// </para>
    /// </summary>
    Task<bool> TakeOverUnconfirmedAccountAsync(Guid userId, string provider, string providerUserId, CancellationToken ct);

    /// <summary>
    /// Creates an Identity user without a password (OAuth-only account).
    /// The caller must have already verified the user's email via an OAuth ID token.
    /// </summary>
    Task<(bool Success, Guid UserId, string[] Errors)> CreateOAuthUserAsync(
        string email, string role, string? firstName);

    /// <summary>
    /// D51 (PD112): the account a provider login (<c>google</c> or <c>apple</c>, and the provider's account id, the ID
    /// token's <c>sub</c>) is stored for, or null. The provider account id is never logged and never returned to a client.
    /// </summary>
    Task<Guid?> FindUserIdByLoginAsync(string provider, string providerUserId, CancellationToken ct);

    /// <summary>
    /// D51 (PD112): stores a provider login for the account. False when the account doesn't exist or that provider
    /// account is already stored (for this account or another one).
    /// </summary>
    Task<bool> AddLoginAsync(Guid userId, string provider, string providerUserId, CancellationToken ct);

    /// <summary>D51 (AC3): compares a provider account with the login the account has stored for that provider.</summary>
    Task<ExternalLoginMatch> GetLoginMatchAsync(Guid userId, string provider, string providerUserId, CancellationToken ct);

    /// <summary>D51 (AS7): the providers (<c>google</c>, <c>apple</c>) the account has a stored login for. Never the provider's account id.</summary>
    Task<IReadOnlyList<string>> GetLoginProvidersAsync(Guid userId, CancellationToken ct);

    /// <summary>D51 (AS2): whether the account has a password. False for an account created with Google or Apple that never set one, and when no such account exists.</summary>
    Task<bool> HasPasswordAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// D53 (A4): whether <paramref name="password"/> is the account's password. False when the account has none or
    /// doesn't exist. Changes nothing and counts nothing: the lockout around it is the caller's.
    /// </summary>
    Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken ct);

    /// <summary>
    /// Verifies <paramref name="currentPassword"/> and that <paramref name="newEmail"/> is
    /// not already in use, then issues a change-email token. The token must only ever be
    /// delivered to the NEW address — it is the proof that the account owner controls it,
    /// not just that they were logged in when the request was made.
    /// </summary>
    Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> GenerateChangeEmailTokenAsync(
        Guid userId, string currentPassword, string newEmail, CancellationToken ct);

    /// <summary>
    /// D51 (AS6): the change-email token for an account <b>without a password</b>, whose owner the caller has already
    /// confirmed another way (Google re-sign-in or the emailed link). Refuses an account that has a password, so this
    /// can never stand in for <see cref="GenerateChangeEmailTokenAsync"/>'s password check. The same rules for the
    /// new address, and the token goes to the NEW address only.
    /// </summary>
    Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> GenerateChangeEmailTokenForPasswordlessAsync(
        Guid userId, string newEmail, CancellationToken ct);

    /// <summary>D51 (PD113): what the password policy says about <paramref name="password"/> for this account. Empty when it passes.</summary>
    Task<string[]> ValidatePasswordAsync(Guid userId, string password, CancellationToken ct);

    /// <summary>D51 (PD113): gives an account that has no password one. Fails when it already has one or the policy refuses it.</summary>
    Task<(bool Success, string[] Errors)> AddPasswordAsync(Guid userId, string newPassword, CancellationToken ct);

    /// <summary>
    /// <paramref name="TokenInvalid"/> mirrors <see cref="ResetPasswordAsync"/> — true when
    /// the failure is the token itself (missing user, malformed, expired) rather than the
    /// new email having been claimed by someone else since the request was made
    /// (<paramref name="EmailTaken"/>). On success, also updates the username to match the
    /// new email — this app treats username and email as always identical (see
    /// <see cref="CreateUserAsync"/>) — so sign-in and every email lookup stays consistent.
    /// </summary>
    Task<(bool Success, string[] Errors, bool TokenInvalid, bool EmailTaken)> ConfirmChangeEmailAsync(
        Guid userId, string newEmail, string token, CancellationToken ct);

    /// <summary>
    /// Returns the email address of every Identity user currently in the given role.
    /// Used for platform-level notices that must reach every admin account, not one
    /// hardcoded address. Empty list if the role has no members or doesn't exist.
    /// </summary>
    Task<IReadOnlyList<string>> GetEmailsInRoleAsync(string role, CancellationToken ct);

}
