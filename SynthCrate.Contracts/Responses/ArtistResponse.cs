namespace SynthCrate.Contracts.Responses;

public record ArtistResponse(
    Guid Id,
    Guid? UserId,
    string FirstName,
    string LastName,
    string Email,
    bool IsActive,
    string? AvatarUrl,
    string? Slug,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? Bio,
    string? ProfileImageUrl,
    string? HeaderImageUrl);
