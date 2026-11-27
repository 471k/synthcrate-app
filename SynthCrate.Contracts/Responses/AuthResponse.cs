namespace SynthCrate.Contracts.Responses;

public record AuthResponse(string AccessToken, string RefreshToken, string TokenType = "Bearer");
