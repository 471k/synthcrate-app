using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;
using StackExchange.Redis;

namespace SynthCrate.Application.Public.Queries;

/// <summary>The public portfolio feed. The template also filtered by distance from a point, using the artist's
/// studio location; studios went with tenancy (P2), so there is no location filter and no distance.</summary>
public record GetPortfolioFeedQuery(
    int Page,
    int PageSize = 24,
    string? Style = null,
    string? Category = null,
    string? Search = null) : IRequest<List<PortfolioImageResponse>>;

public class GetPortfolioFeedHandler(IAppDbContext db, IConnectionMultiplexer redis)
    : IRequestHandler<GetPortfolioFeedQuery, List<PortfolioImageResponse>>
{
    public async Task<List<PortfolioImageResponse>> Handle(
        GetPortfolioFeedQuery query, CancellationToken ct)
    {
        // Approved: public portfolio discovery. The IgnoreQueryFilters call below is kept (extraction 2.1 item 6);
        // the explicit DeletedAt predicate on the artist is what excludes soft-deleted creators.

        // 1. Load portfolio images with artist.
        IQueryable<PortfolioImage> imageQuery = db.PortfolioImages
            .IgnoreQueryFilters()
            .Include(p => p.Artist)
            .Where(p => p.Artist.DeletedAt == null && !string.IsNullOrEmpty(p.Artist.Slug));

        if (!string.IsNullOrWhiteSpace(query.Style))
            imageQuery = imageQuery.Where(p => p.Style == query.Style);

        if (!string.IsNullOrWhiteSpace(query.Category))
            imageQuery = imageQuery.Where(p => p.Category == query.Category);

        // Known limitation: leading-wildcard Contains() across 4 columns can't use an index and
        // runs on every debounced keystroke from this unauthenticated public endpoint. Matches
        // existing precedent (GetArtistsQuery/GetClientsQuery) rather than introducing a new
        // pattern; revisit with full-text search or a MySQL FULLTEXT index if this becomes hot.
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string search = query.Search.Trim().ToLower();

            imageQuery = imageQuery.Where(p =>
                (p.Style != null && p.Style.ToLower().Contains(search)) ||
                p.Artist.FirstName.ToLower().Contains(search) ||
                p.Artist.LastName.ToLower().Contains(search));
        }

        List<PortfolioImage> images = await imageQuery
            .OrderByDescending(p => p.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(ct);

        if (images.Count == 0) return [];

        List<Guid> imageIds = images.Select(p => p.Id).ToList();
        List<Guid> artistIds = images.Select(p => p.ArtistId).Distinct().ToList();

        // 2. Per-image review aggregates.
        Dictionary<Guid, (int Sum, int Count)> imageReviews = await db.Reviews
            .Where(r => r.PortfolioImageId.HasValue && imageIds.Contains(r.PortfolioImageId!.Value))
            .GroupBy(r => r.PortfolioImageId!.Value)
            .Select(g => new { Id = g.Key, Sum = g.Sum(r => r.Rating), Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => (x.Sum, x.Count), ct);

        // 3. Artist-level review aggregates.
        Dictionary<Guid, (int Sum, int Count)> artistReviews = await db.Reviews
            .Where(r => r.ArtistId.HasValue && artistIds.Contains(r.ArtistId!.Value))
            .GroupBy(r => r.ArtistId!.Value)
            .Select(g => new { Id = g.Key, Sum = g.Sum(r => r.Rating), Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => (x.Sum, x.Count), ct);

        // 4. Redis view counts — batch MGET (falls back to 0 if Redis is unavailable).
        Dictionary<Guid, long> viewCounts;
        try
        {
            IDatabase redisDb = redis.GetDatabase();
            RedisKey[] redisKeys = artistIds.Select(id => (RedisKey)$"portfolio:views:{id}").ToArray();
            RedisValue[] redisValues = await redisDb.StringGetAsync(redisKeys);
            viewCounts = artistIds
                .Zip(redisValues, (id, v) => (id, count: v.HasValue ? (long)v : 0L))
                .ToDictionary(x => x.id, x => x.count);
        }
        catch
        {
            viewCounts = artistIds.ToDictionary(id => id, _ => 0L);
        }

        // 5. Score, sort, project.
        // Bayesian blend: 60% image rating, 40% artist rating when both have reviews.
        return images
            .Select(img =>
            {
                imageReviews.TryGetValue(img.Id, out (int Sum, int Count) ir);
                artistReviews.TryGetValue(img.ArtistId, out (int Sum, int Count) ar);
                viewCounts.TryGetValue(img.ArtistId, out long views);

                // Ranking, not display: a double mean with a 3.5 prior. The shown numbers come from RatingDisplay below.
                double imageAvg = ir.Count > 0 ? (double)ir.Sum / ir.Count : 3.5;
                double artistAvg = ar.Count > 0 ? (double)ar.Sum / ar.Count : 3.5;
                double blended = ir.Count > 0 ? imageAvg * 0.6 + artistAvg * 0.4 : artistAvg;
                double bayesian = (ir.Count * blended + 5 * 3.5) / (ir.Count + 5);
                double score = bayesian * 0.7 + Math.Log10(views + 1) * 0.3;

                return (Image: img, Score: score, Ir: ir, Ar: ar, Views: views);
            })
            .OrderByDescending(x => x.Score)
            .Select(x =>
            {
                Artist a = x.Image.Artist;

                return new PortfolioImageResponse(
                    ImageId: x.Image.Id,
                    ImageUrl: x.Image.ImageUrl,
                    Style: x.Image.Style,
                    Category: x.Image.Category,
                    ArtistName: $"{a.FirstName} {a.LastName}".Trim(),
                    ArtistSlug: a.Slug!,
                    AverageRating: RatingDisplay.Average(x.Ar.Sum, x.Ar.Count),
                    ReviewCount: x.Ar.Count,
                    ImageAverageRating: RatingDisplay.Average(x.Ir.Sum, x.Ir.Count),
                    ImageReviewCount: x.Ir.Count,
                    ViewCount: x.Views);
            })
            .ToList();
    }
}
