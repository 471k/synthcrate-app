namespace SynthCrate.Contracts.Responses;

/// <summary>
/// D51 (AS7): the caller's own account. <paramref name="SignInMethods"/> holds <c>password</c>, <c>google</c> and
/// <c>apple</c>, from whether a password is set and the provider logins stored for the account (PD112). The provider's
/// account id is never part of it.
/// </summary>
public record MyAccountResponse(string Email, bool HasPassword, IReadOnlyList<string> SignInMethods, bool EmailConfirmed);

/// <summary>D51 (AS3): a single-use nonce to start Google sign-in with, valid until <paramref name="ExpiresAt"/> (5 minutes).</summary>
public record ReauthNonceResponse(string Nonce, DateTime ExpiresAt);
