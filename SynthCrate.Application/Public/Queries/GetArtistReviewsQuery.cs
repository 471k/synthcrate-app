using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Public.Queries;

public record GetArtistReviewsQuery(string Slug) : IRequest<ReviewListResponse>;

public class GetArtistReviewsHandler(IAppDbContext db)
    : IRequestHandler<GetArtistReviewsQuery, ReviewListResponse>
{
    public async Task<ReviewListResponse> Handle(
        GetArtistReviewsQuery query, CancellationToken ct)
    {
        // Approved: public review read — see architecture.md AllowAnonymous Exceptions and IgnoreQueryFilters entry 19.
        Domain.Entities.Artist? artist = await db.Artists
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.Slug == query.Slug && a.DeletedAt == null, ct);

        if (artist is null) return new ReviewListResponse([], null, 0);

        // "Verified" meant the author had a completed booking. Bookings were removed in the extraction
        // (2026-11-25), so no review is verified until a music equivalent exists.
        HashSet<Guid> verifiedUserIds = [];

        IQueryable<Domain.Entities.Review> reviews = db.Reviews.Where(r => r.ArtistId == artist.Id);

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
