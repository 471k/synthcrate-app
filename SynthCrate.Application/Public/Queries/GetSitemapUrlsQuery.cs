namespace SynthCrate.Application.Public.Queries;

/// <summary>
/// A sitemap row (risk-areas P6.5 builds the sharded sitemaps from these: Application/Seo/SeoQueries.cs, SitemapBuilder).
/// The file keeps its old name because frontend/scripts/__tests__/siteRoutes.test.ts reads <see cref="SitemapPaths"/> here.
/// A sitemap row. <c>LastModified</c> is null for static pages, which have no meaningful date.</summary>
public record SitemapUrlEntry(string Path, DateTime? LastModified);

public static class SitemapPaths
{
    // Public, indexable marketing surfaces. Policy pages stay indexable but are deliberately not
    // listed. Keep in step with frontend/src/shared/seo/siteRoutes.ts (a frontend test asserts it,
    // against the billing-off route set). UX9 (2026-11-28): /features and /faq were deleted and
    // /pricing is routed only while Billing is on; turning Billing on must re-add "/pricing" here.
    public static readonly IReadOnlyList<string> Marketing =
    [
        "/", "/discover", "/contact",
    ];
}
