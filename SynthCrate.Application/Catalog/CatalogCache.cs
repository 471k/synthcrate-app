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

/// <summary>One place for every public catalog cache key, so a takedown invalidates exactly what the readers cache.</summary>
public static class CatalogCacheKeys
{
    public static string Track(string slug) => $"catalog:track:{slug}";
    public static string Release(string slug) => $"catalog:release:{slug}";
    public static string Creator(string slug) => $"catalog:creator:{slug}";
    public static string SeoTrack(string slug) => $"seo:track:{slug}";
    public static string SeoRelease(string slug) => $"seo:release:{slug}";
    public static string SeoCreator(string slug) => $"seo:creator:{slug}";
    public static string Embed(string slug) => $"embed:track:{slug}";
    public static string SeoGenre(string slug) => $"seo:genre:{slug}";
    public static string SeoChart(string slug) => $"seo:chart:{slug}";

    /// <summary>The chart pages' SEO payloads: any visibility change can alter a chart.</summary>
    public static IEnumerable<string> ForCharts() => [SeoChart("top-100"), SeoChart("hype"), SeoChart("staff-picks")];

    /// <summary>Every key a track page contributes (catalog, SEO payload, embed data).</summary>
    public static IEnumerable<string> ForTrack(string slug) => [Track(slug), SeoTrack(slug), Embed(slug)];

    public static IEnumerable<string> ForRelease(string slug) => [Release(slug), SeoRelease(slug)];

    public static IEnumerable<string> ForCreator(string slug) => [Creator(slug), SeoCreator(slug)];
}
