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
    string? HeaderImageUrl,
    // SF3 (D29): set only on GET /artists/me, so a creator's UI knows it is read-only; every other read leaves it null
    // and listeners never learn a creator's suspension.
    bool? IsSuspended = null);
