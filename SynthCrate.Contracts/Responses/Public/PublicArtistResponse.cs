namespace SynthCrate.Contracts.Responses.Public;

public record PublicArtistResponse(
    Guid ArtistId,
    string Name,
    string Slug,
    string? Bio,
    string? ProfileImageUrl,
    IReadOnlyList<ArtistPortfolioImageResponse> PortfolioImages,
    decimal? AverageRating,
    int ReviewCount,
    bool IsOwnProfile,
    IReadOnlyList<PublicSocialLinkResponse> SocialLinks);
