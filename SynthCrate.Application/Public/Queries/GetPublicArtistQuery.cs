using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Social;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Public.Queries;

public record GetPublicArtistQuery(string Slug, Guid? CurrentUserId)
    : IRequest<PublicArtistResponse?>;

public class GetPublicArtistHandler(IAppDbContext db)
    : IRequestHandler<GetPublicArtistQuery, PublicArtistResponse?>
{
    public async Task<PublicArtistResponse?> Handle(
        GetPublicArtistQuery query, CancellationToken ct)
    {
        // Approved: public portfolio query — see architecture.md AllowAnonymous Exceptions.
        Artist? artist = await db.Artists
            .IgnoreQueryFilters()
            .Include(a => a.Portfolio)
            .FirstOrDefaultAsync(a => a.Slug == query.Slug && a.DeletedAt == null && a.SuspendedAt == null, ct);

        // A suspended creator is hidden here as everywhere else (UX3; CatalogVisibility). The template also hid an
        // artist whose studio was inactive; studios went with tenancy (P2).
        if (artist is null) return null;

        // Artist-level review aggregate.
        // Approved: public portfolio query.
        var reviewStats = await db.Reviews
            .Where(r => r.ArtistId == artist.Id)
            .GroupBy(_ => 1)
            .Select(g => new { Sum = g.Sum(r => r.Rating), Count = g.Count() })
            .FirstOrDefaultAsync(ct);

        bool isOwnProfile = query.CurrentUserId.HasValue
                         && artist.UserId == query.CurrentUserId;

        IReadOnlyList<PublicSocialLinkResponse> socialLinks = await PublicSocialLinks.ForArtistAsync(db, artist.Id, ct);

        return new PublicArtistResponse(
            artist.Id,
            $"{artist.FirstName} {artist.LastName}",
            artist.Slug!,
            artist.Bio,
            artist.ProfileImageUrl,
            artist.Portfolio
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => new ArtistPortfolioImageResponse(p.Id, p.ImageUrl, p.Style, p.Category))
                .ToList(),
            RatingDisplay.Average(reviewStats?.Sum ?? 0, reviewStats?.Count ?? 0),
            reviewStats?.Count ?? 0,
            isOwnProfile,
            socialLinks);
    }
}
