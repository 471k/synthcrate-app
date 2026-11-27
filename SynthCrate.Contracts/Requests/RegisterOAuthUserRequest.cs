namespace SynthCrate.Contracts.Requests;

/// <summary>Sign-up with an OAuth ID token instead of a password. The role is "listener".</summary>
public record RegisterOAuthUserRequest(
    string Provider,
    string IdToken,
    string Role);
