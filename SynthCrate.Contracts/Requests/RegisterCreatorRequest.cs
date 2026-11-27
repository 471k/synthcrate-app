namespace SynthCrate.Contracts.Requests;

/// <summary>Direct creator sign-up (P2, Phi 2026-11-25): an account in the "creator" role and its creator profile
/// (an Artist row) in one call, with no studio.</summary>
public record RegisterCreatorRequest(string Email, string Password, string FirstName, string LastName);
