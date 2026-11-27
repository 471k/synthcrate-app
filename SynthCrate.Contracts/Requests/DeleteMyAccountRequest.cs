namespace SynthCrate.Contracts.Requests;

/// <summary>Deleting your own account re-confirms your password.</summary>
public record DeleteMyAccountRequest(string Password);
