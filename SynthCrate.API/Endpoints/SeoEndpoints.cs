using MediatR;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Catalog-scale SEO (risk-areas P6), all anonymous reads (architecture.md "AllowAnonymous Exceptions": the visibility
/// rule on every query, `public-read` rate limit, short shared caching). The SEO payload is the single source for
/// the SPA's head and the crawler shell. The crawler shell and the embed answer HTML, including for 404 and 410, and
/// 301 to the current path for an old slug. Only the embed may be framed.
/// </summary>
public static class SeoEndpoints
{
    public const string FrameDeny = "frame-ancestors 'none'";
    public const string FrameAnywhere = "frame-ancestors *";

    public static void MapSeoEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder pub = app.MapGroup("/api/v1/public");
        pub.MapGet("/seo/{type}/{slug}", GetPayload).AllowAnonymous().RequireRateLimiting("public-read");
        pub.MapGet("/seo-shell/{type}/{slug}", GetShell).AllowAnonymous().RequireRateLimiting("public-read");
        pub.MapGet("/embed/{type}/{slug}", GetEmbed).AllowAnonymous().RequireRateLimiting("public-read");

        app.MapGet("/api/v1/releases/{slug}", GetRelease).AllowAnonymous().RequireRateLimiting("public-read");
        app.MapGet("/api/v1/creators/{slug}", GetCreator).AllowAnonymous().RequireRateLimiting("public-read");
        app.MapGet("/api/v1/genres", GetGenreList).AllowAnonymous().RequireRateLimiting("public-read");
        app.MapGet("/api/v1/genres/{slug}", GetGenre).AllowAnonymous().RequireRateLimiting("public-read");

        // Root-level: search engines expect these at the site root (nginx proxies them to the API).
        app.MapGet("/sitemap.xml", GetSitemapIndex).AllowAnonymous().RequireRateLimiting("public-read");
        app.MapGet("/sitemaps/{name}.xml", GetSitemapShard).AllowAnonymous().RequireRateLimiting("public-read");
        app.MapGet("/robots.txt", GetRobots).AllowAnonymous().RequireRateLimiting("public-read");
    }

    private static async Task<IResult> GetPayload(string type, string slug, HttpContext http, ISender mediator, CancellationToken ct)
    {
        SeoPayloadResponse payload = await mediator.Send(new GetSeoPayloadQuery(type, slug), ct);
        http.Response.Headers.CacheControl = "public, max-age=300";
        return Results.Ok(payload);
    }

    private static Task<IResult> GetShell(string type, string slug, HttpContext http, ISender mediator, CancellationToken ct) =>
        HtmlAsync(http, FrameDeny, () => mediator.Send(new GetSeoShellQuery(type, slug), ct));

    private static Task<IResult> GetEmbed(string type, string slug, HttpContext http, ISender mediator, CancellationToken ct) =>
        HtmlAsync(http, FrameAnywhere, () => mediator.Send(new GetEmbedQuery(type, slug), ct), embed: true);

    /// <summary>HTML pages answer HTML at every status: the page, a 301 to the current path, or a minimal 404/410.</summary>
    private static async Task<IResult> HtmlAsync(HttpContext http, string frameAncestors, Func<Task<string>> render, bool embed = false)
    {
        http.Response.Headers.ContentSecurityPolicy = frameAncestors;
        if (!embed) http.Response.Headers.XFrameOptions = "DENY";
        try
        {
            string html = await render();
            http.Response.Headers.CacheControl = "public, max-age=300";
            return Results.Content(html, "text/html; charset=utf-8");
        }
        catch (MovedPermanentlyException moved)
        {
            return Results.Redirect(embed ? "/embed" + moved.Location : moved.Location, permanent: true);
        }
        catch (GoneException)
        {
            return Results.Content(SeoShellRenderer.Status(410), "text/html; charset=utf-8", statusCode: StatusCodes.Status410Gone);
        }
        catch (NotFoundException)
        {
            return Results.Content(SeoShellRenderer.Status(404), "text/html; charset=utf-8", statusCode: StatusCodes.Status404NotFound);
        }
    }

    private static async Task<IResult> GetRelease(string slug, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetPublicReleaseQuery(slug), ct));

    private static async Task<IResult> GetCreator(string slug, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetPublicCreatorQuery(slug), ct));

    private static async Task<IResult> GetGenreList(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetPublicGenreListQuery(), ct));

    /// <summary>A family's page; <c>sub</c> (D50 GS5) narrows the list to one of its sub-genres, by slug.</summary>
    private static async Task<IResult> GetGenre(string slug, ISender mediator, CancellationToken ct, string? sub = null) =>
        Results.Ok(await mediator.Send(new GetPublicGenreQuery(slug, sub), ct));

    private static async Task<IResult> GetSitemapIndex(HttpContext http, ISender mediator, CancellationToken ct)
    {
        string xml = await mediator.Send(new GetSitemapIndexQuery(), ct);
        http.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Content(xml, "application/xml; charset=utf-8");
    }

    private static async Task<IResult> GetSitemapShard(string name, HttpContext http, ISender mediator, CancellationToken ct)
    {
        byte[]? shard = await mediator.Send(new GetSitemapShardQuery(name), ct);
        if (shard is null) return Results.NotFound();
        http.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Bytes(shard, "application/xml; charset=utf-8");
    }

    private static async Task<IResult> GetRobots(HttpContext http, ISender mediator, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Text(await mediator.Send(new GetRobotsTxtQuery(), ct), "text/plain; charset=utf-8");
    }
}
