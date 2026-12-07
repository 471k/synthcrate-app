namespace SynthCrate.Contracts.Requests;

/// <summary>
/// D51 (PD113): sets a password on an account that has none, confirmed with exactly one of a fresh Google ID token or
/// the token of the emailed link. The account can then also sign in with its email and this password.
/// </summary>
public record SetPasswordRequest(string NewPassword, string? GoogleIdToken = null, string? ConfirmationToken = null);
