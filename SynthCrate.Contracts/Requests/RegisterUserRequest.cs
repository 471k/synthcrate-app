namespace SynthCrate.Contracts.Requests;

public record RegisterUserRequest(string Email, string Password, string Role, string? FirstName = null);
