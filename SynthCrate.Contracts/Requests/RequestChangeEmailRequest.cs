namespace SynthCrate.Contracts.Requests;

/// <summary>
/// Asks to change the account's email. Exactly one confirmation (D51, AS6): <paramref name="CurrentPassword"/> for an
/// account that has one; otherwise a fresh Google ID token or the token of the emailed link. The new address then
/// gets a confirmation mail, as before.
/// </summary>
public record RequestChangeEmailRequest(
    string? CurrentPassword, string NewEmail, string? GoogleIdToken = null, string? ConfirmationToken = null);
