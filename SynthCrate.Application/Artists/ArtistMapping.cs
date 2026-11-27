using SynthCrate.Contracts.Responses;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Artists;

/// <summary>The one Artist-to-ArtistResponse mapping (it lived on the studio-roster CreateArtistHandler until
/// that went with the studio features, Phi 2026-11-25).</summary>
internal static class ArtistMapping
{
    internal static ArtistResponse Map(Artist a) =>
        new(a.Id, a.UserId, a.FirstName, a.LastName, a.Email,
            a.IsActive, a.AvatarUrl,
            a.Portfolio.OrderByDescending(p => p.CreatedAt)
                .Select(p => new ArtistPortfolioImageResponse(p.Id, p.ImageUrl, p.Style, p.Category))
                .ToList(),
            a.Slug, a.CreatedAt, a.UpdatedAt);
}
