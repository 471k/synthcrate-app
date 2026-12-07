namespace SynthCrate.Contracts.Requests;

/// <summary>D51 (AS3): asks for a re-sign-in nonce for one account action (<c>delete-account</c>, <c>change-email</c>, <c>set-password</c>).</summary>
public record ReauthNonceRequest(string Action);

/// <summary>D51 (AS4): asks for a single-use confirmation link, emailed to the account's current address, for one account action.</summary>
public record AccountActionLinkRequest(string Action);
