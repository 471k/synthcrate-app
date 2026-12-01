namespace SynthCrate.Contracts.Requests;

public record UpdateArtistRequest(
    string FirstName,
    string LastName,
    string Email,
    string? Slug = null,
    // Full replacement, like the other fields: null or blank clears the bio (D16 P2).
    string? Bio = null);
