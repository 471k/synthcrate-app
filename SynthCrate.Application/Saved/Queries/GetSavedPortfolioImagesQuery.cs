using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Saved.Queries;

public record GetSavedPortfolioImagesQuery(Guid UserId, int Page = 1, int PageSize = 24)
    : IRequest<List<PortfolioImageResponse>>;

public class GetSavedPortfolioImagesHandler(IAppDbContext db)
    : IRequestHandler<GetSavedPortfolioImagesQuery, List<PortfolioImageResponse>>
{
    public async Task<List<PortfolioImageResponse>> Handle(
        GetSavedPortfolioImagesQuery query, CancellationToken ct)
    {
        // Approved: a user's own saves, read with IgnoreQueryFilters() (kept per extraction 2.1 item 6) so the include
        // chain loads soft-deleted images and artists too; those are dropped below rather than shown.
        List<SavedPortfolioImage> saved = await db.SavedPortfolioImages
            .Where(s => s.UserId == query.UserId)
            .OrderByDescending(s => s.SavedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Include(s => s.PortfolioImage)
                .ThenInclude(p => p.Artist)
            .IgnoreQueryFilters()
            .ToListAsync(ct);

        if (saved.Count == 0) return [];

        // The template dropped saves whose artist's studio was inactive; with no studios (P2) a save is dropped when its
        // image or its artist is soft-deleted.
        return saved
            .Where(s => s.PortfolioImage.DeletedAt == null && s.PortfolioImage.Artist.DeletedAt == null)
            .Select(s =>
            {
                PortfolioImage img = s.PortfolioImage;
                Artist artist = img.Artist;

                return new PortfolioImageResponse(
                    ImageId: img.Id,
                    ImageUrl: img.ImageUrl,
                    Style: img.Style,
                    Category: img.Category,
                    ArtistName: $"{artist.FirstName} {artist.LastName}".Trim(),
                    ArtistSlug: artist.Slug!,
                    AverageRating: null,
                    ReviewCount: 0,
                    ImageAverageRating: null,
                    ImageReviewCount: 0,
                    ViewCount: 0L);
            })
            .ToList();
    }
}
