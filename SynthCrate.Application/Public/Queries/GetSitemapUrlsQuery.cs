using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Public.Queries;

/// <summary>A sitemap row. <c>LastModified</c> is null for static pages, which have no meaningful date.</summary>
public record SitemapUrlEntry(string Path, DateTime? LastModified);

public static class SitemapPaths
{
    // Public, indexable marketing surfaces. Policy pages stay indexable but are deliberately not
    // listed. Keep in step with frontend/src/shared/seo/siteRoutes.ts (a frontend test asserts it).
    public static readonly IReadOnlyList<string> Marketing =
    [
        "/", "/features", "/pricing", "/faq", "/discover", "/contact",
    ];
}

public record GetSitemapUrlsQuery : IRequest<List<SitemapUrlEntry>>;

public class GetSitemapUrlsHandler(IAppDbContext db)
    : IRequestHandler<GetSitemapUrlsQuery, List<SitemapUrlEntry>>
{
    public async Task<List<SitemapUrlEntry>> Handle(GetSitemapUrlsQuery query, CancellationToken ct)
    {
        List<SitemapUrlEntry> marketingUrls = SitemapPaths.Marketing
            .Select(path => new SitemapUrlEntry(path, null))
            .ToList();

        // Approved: public SEO sitemap — same justification as GetPublicArtistQuery (#2 in architecture.md's
        // IgnoreQueryFilters table). Only active, non-deleted artists with a slug are listed. The template also
        // required the artist's studio to be active; studios went with tenancy (P2).

        List<SitemapUrlEntry> artistUrls = await db.Artists
            .IgnoreQueryFilters()
            .Where(a => a.DeletedAt == null && a.IsActive && a.Slug != null)
            .Select(a => new SitemapUrlEntry($"/artist/{a.Slug}", a.UpdatedAt))
            .ToListAsync(ct);

        return marketingUrls.Concat(artistUrls).ToList();
    }
}
