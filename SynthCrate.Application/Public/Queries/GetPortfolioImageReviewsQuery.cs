using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Public.Queries;

public record GetPortfolioImageReviewsQuery(Guid ImageId) : IRequest<ReviewListResponse>;

public class GetPortfolioImageReviewsHandler(IAppDbContext db)
    : IRequestHandler<GetPortfolioImageReviewsQuery, ReviewListResponse>
{
    public async Task<ReviewListResponse> Handle(
        GetPortfolioImageReviewsQuery query, CancellationToken ct)
    {
        // Approved: public review read, cross-tenant — see architecture.md IgnoreQueryFilters entry 21.
        // DeletedAt == null is a no-op today, kept for consistency with the artist lookup in
        // GetArtistReviewsQuery: nothing sets PortfolioImage.DeletedAt (removal is a hard RemoveRange in
        // UpdateArtistPortfolioCommand), so no soft-deleted image exists for it to exclude. It becomes
        // correct, not dead, the day portfolio images are soft-deleted. Deliberately untested: a test
        // would assert behaviour that cannot occur.
        Domain.Entities.PortfolioImage? image = await db.PortfolioImages
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == query.ImageId && p.DeletedAt == null, ct);

        if (image is null) return new ReviewListResponse([], null, 0);

        // "Verified" meant the author had a completed booking. Bookings were removed in the extraction
        // (2026-11-25), so no review is verified until a music equivalent exists.
        HashSet<Guid> verifiedUserIds = [];

        IQueryable<Domain.Entities.Review> reviews = db.Reviews.Where(r => r.PortfolioImageId == query.ImageId);

        List<ReviewResponse> newest = await reviews
            .OrderByDescending(r => r.CreatedAt)
            .Take(50)
            .Select(r => new ReviewResponse(
                r.Id, r.AuthorName, r.Rating, r.Body, r.CreatedAt,
                verifiedUserIds.Contains(r.AuthorUserId),
                r.OwnerResponse, r.OwnerResponseAt))
            .ToListAsync(ct);

        // The summary covers every review, not just the newest 50 above, and uses the one display rule.
        var stats = await reviews
            .GroupBy(_ => 1)
            .Select(g => new { Sum = g.Sum(r => r.Rating), Count = g.Count() })
            .FirstOrDefaultAsync(ct);
        int count = stats?.Count ?? 0;

        return new ReviewListResponse(newest, RatingDisplay.Average(stats?.Sum ?? 0, count), count);
    }
}
