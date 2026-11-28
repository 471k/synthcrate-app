namespace SynthCrate.Application.Catalog;

/// <summary>
/// The shared cache for public catalog payloads (risk-areas P5.4, P6): Redis through <c>IDistributedCache</c>, never
/// process memory. Writers that change what the public may see remove the affected keys here.
/// </summary>
public interface ICatalogCache
{
    Task<string?> GetAsync(string key, CancellationToken ct);
    Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken ct);
    Task RemoveAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
}

/// <summary>
/// One place for every public catalog cache key, so a takedown invalidates exactly what the readers cache. Slugs are
/// lowercased: stored slugs are lowercase and MySQL matches a route slug whatever its case, so a mixed-case URL must
/// share the stored slug's key or a takedown would leave it cached.
/// </summary>
public static class CatalogCacheKeys
{
    public static string Track(string slug) => $"catalog:track:{Normalize(slug)}";
    public static string Release(string slug) => $"catalog:release:{Normalize(slug)}";
    public static string Creator(string slug) => $"catalog:creator:{Normalize(slug)}";
    public static string SeoTrack(string slug) => $"seo:track:{Normalize(slug)}";
    public static string SeoRelease(string slug) => $"seo:release:{Normalize(slug)}";
    public static string SeoCreator(string slug) => $"seo:creator:{Normalize(slug)}";
    public static string Embed(string slug) => $"embed:track:{Normalize(slug)}";
    public static string SeoGenre(string slug) => $"seo:genre:{Normalize(slug)}";
    public static string SeoChart(string slug) => $"seo:chart:{Normalize(slug)}";

    private static string Normalize(string slug) => slug.ToLowerInvariant();

    /// <summary>The chart pages' SEO payloads: any visibility change can alter a chart.</summary>
    public static IEnumerable<string> ForCharts() => [SeoChart("top-100"), SeoChart("hype"), SeoChart("staff-picks")];

    /// <summary>Every key a track page contributes (catalog, SEO payload, embed data).</summary>
    public static IEnumerable<string> ForTrack(string slug) => [Track(slug), SeoTrack(slug), Embed(slug)];

    public static IEnumerable<string> ForRelease(string slug) => [Release(slug), SeoRelease(slug)];

    public static IEnumerable<string> ForCreator(string slug) => [Creator(slug), SeoCreator(slug)];
}
