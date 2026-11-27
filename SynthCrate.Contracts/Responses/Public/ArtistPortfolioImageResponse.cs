namespace SynthCrate.Contracts.Responses.Public;

public record ArtistPortfolioImageResponse(Guid ImageId, string ImageUrl, string? Style, string? Category);
