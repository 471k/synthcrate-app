namespace SynthCrate.Contracts.Requests;

/// <summary>
/// Deleting your own account re-confirms it's you with exactly one of these (D51, AS5): the <paramref name="Password"/>
/// for an account that has one; for an account without a password, a fresh Google ID token started with a nonce from
/// <c>POST /account/reauth/nonce</c> (<paramref name="GoogleIdToken"/>), or the token of the emailed link
/// (<paramref name="ConfirmationToken"/>).
/// </summary>
public record DeleteMyAccountRequest(string? Password, string? GoogleIdToken = null, string? ConfirmationToken = null);
