using SynthCrate.Contracts.Responses.Public;

namespace SynthCrate.Contracts.Responses;

public record ArtistResponse(
    Guid Id,
    Guid? UserId,
    string FirstName,
    string LastName,
    string Email,
    bool IsActive,
    string? AvatarUrl,
    List<ArtistPortfolioImageResponse> PortfolioImages,
    string? Slug,
    DateTime CreatedAt,
    DateTime UpdatedAt);
