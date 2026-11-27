namespace SynthCrate.Contracts.Requests;

public record UpdateArtistRequest(
    string FirstName,
    string LastName,
    string Email,
    string? Slug = null);
