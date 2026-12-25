namespace SynthCrate.Contracts.Requests;

/// <summary>D68 (SE5): signs the device out that holds this refresh token.</summary>
public record LogoutRequest(string RefreshToken);
