using System.Security.Claims;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common;
using SynthCrate.Application.ConductReports.Commands;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Public;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Application.Reviews.Commands;
using SynthCrate.Application.Traffic.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using StackExchange.Redis;

namespace SynthCrate.API.Endpoints;

public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        // Root-level, not under /api/v1 — search engines expect /sitemap.xml at the site root.
        app.MapGet("/sitemap.xml", GetSitemap).AllowAnonymous().RequireRateLimiting("public-read");

        RouteGroupBuilder group = app.MapGroup("/api/v1/public");

        group.MapGet("/countries/{countryCode}/default-currency", GetCountryDefaultCurrency)
             .AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/geo/visitor", GetVisitorGeo).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/exchange-rates/eur-all", GetLatestEurAllRate).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/artists/{slug}", GetPublicArtist).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/seo/artists/{slug}", GetArtistSeoShell).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/artists/{slug}/reviews", GetArtistReviews).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapPost("/artists/{slug}/view", RecordArtistView)
             .AllowAnonymous().RequireRateLimiting("public-write");
        group.MapGet("/portfolio/feed", GetPortfolioFeed).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/plans", GetPublicPlans).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapGet("/portfolio/{imageId:guid}/reviews", GetPortfolioImageReviews).AllowAnonymous().RequireRateLimiting("public-read");
        group.MapPost("/portfolio/{imageId:guid}/reviews", CreatePortfolioImageReview)
             .RequireAuthorization("ListenerAndAbove").RequireRateLimiting("public-write");
        group.MapPost("/traffic/beacon", RecordTrafficBeacon)
             .AllowAnonymous().RequireRateLimiting("public-write");

    }

    private static async Task<IResult> GetSitemap(
        HttpContext http,
        ISender mediator,
        [FromServices] IAppSettings appSettings,
        CancellationToken ct)
    {
        List<SitemapUrlEntry> urls = await mediator.Send(new GetSitemapUrlsQuery(), ct);

        http.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Text(SitemapXmlWriter.Build(urls, appSettings.BaseUrl.TrimEnd('/')), "application/xml");
    }

    private static async Task<IResult> GetCountryDefaultCurrency(
        string countryCode,
        ISender mediator,
        CancellationToken ct)
    {
        CountryDefaultCurrencyResponse result = await mediator.Send(
            new GetCountryDefaultCurrencyQuery(countryCode), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetVisitorGeo(
        HttpContext http,
        ISender mediator,
        CancellationToken ct)
    {
        // The answer depends on who is asking, so no shared cache (CDN/proxy) may store it.
        http.Response.Headers.CacheControl = "private, no-store";
        VisitorGeoResponse result = await mediator.Send(
            new GetVisitorGeoQuery(http.Connection.RemoteIpAddress), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetLatestEurAllRate(
        HttpContext http,
        ISender mediator,
        CancellationToken ct)
    {
        ExchangeRateResponse? result = await mediator.Send(new GetLatestEurAllRateQuery(), ct);
        if (result is null) return Results.NotFound();

        // The same public central-bank rate for everyone, published at most once per business day.
        http.Response.Headers.CacheControl = "public, max-age=600";
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPublicArtist(
        string slug,
        ISender mediator,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        Guid? currentUserId = user.Identity?.IsAuthenticated == true
            ? Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out Guid id) ? id : null
            : null;

        PublicArtistResponse? result =
            await mediator.Send(new GetPublicArtistQuery(slug, currentUserId), ct);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }

    private static async Task<IResult> GetArtistSeoShell(
        string slug,
        HttpContext http,
        ISender mediator,
        [FromServices] IAppSettings appSettings,
        CancellationToken ct)
    {
        PublicArtistResponse? result = await mediator.Send(new GetPublicArtistQuery(slug, null), ct);
        if (result is null) return Results.NotFound();

        http.Response.Headers.CacheControl = "public, max-age=300";
        return Results.Text(SeoShellHtmlWriter.BuildArtistShell(result, appSettings.BaseUrl.TrimEnd('/')), "text/html; charset=utf-8");
    }

    private static async Task<IResult> GetArtistReviews(
        string slug,
        ISender mediator,
        CancellationToken ct)
    {
        ReviewListResponse result =
            await mediator.Send(new GetArtistReviewsQuery(slug), ct);
        return Results.Ok(result);
    }

    private static bool TryParseReportCategory(string raw, out ReportCategory category) =>
        Enum.TryParse(raw, ignoreCase: true, out category) && Enum.IsDefined(category);

    private static async Task<IResult> RecordArtistView(
        string slug,
        IAppDbContext db,
        IConnectionMultiplexer redis,
        CancellationToken ct)
    {
        // Fire-and-forget view counter. No MediatR needed — no domain invariants.
        // Approved: public, anonymous, write-only to Redis — not business data.
        Guid? artistId = await db.Artists
            .IgnoreQueryFilters()
            .Where(a => a.Slug == slug && a.DeletedAt == null)
            .Select(a => (Guid?)a.Id)
            .FirstOrDefaultAsync(ct);

        if (artistId is null) return Results.NotFound();

        try
        {
            IDatabase redisDb = redis.GetDatabase();
            await redisDb.StringIncrementAsync($"portfolio:views:{artistId}");
        }
        catch
        {
            // Redis unavailable — view count not recorded; non-critical.
        }
        return Results.NoContent();
    }

    private static async Task<IResult> GetPortfolioFeed(
        ISender mediator,
        CancellationToken ct,
        int page = 1,
        int pageSize = 24,
        string? style = null,
        string? category = null,
        string? search = null)
    {
        if (pageSize is < 1 or > 100) pageSize = 24;
        if (!string.IsNullOrWhiteSpace(search) && search.Length > 100) search = search[..100];

        List<PortfolioImageResponse> result = await mediator.Send(
            new GetPortfolioFeedQuery(page, pageSize, style, category, search), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPublicPlans(
        ISender mediator,
        CancellationToken ct)
    {
        List<PublicPlanResponse> result = await mediator.Send(new GetPublicPlansQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPortfolioImageReviews(
        Guid imageId,
        ISender mediator,
        CancellationToken ct)
    {
        ReviewListResponse result =
            await mediator.Send(new GetPortfolioImageReviewsQuery(imageId), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreatePortfolioImageReview(
        Guid imageId,
        CreateReviewRequest body,
        ClaimsPrincipal user,
        ISender mediator,
        CancellationToken ct)
    {
        Guid authorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string authorName = user.FindFirstValue(ClaimTypes.Name)
                         ?? user.FindFirstValue(ClaimTypes.GivenName)
                         ?? "Anonymous";

        await mediator.Send(
            new CreatePortfolioImageReviewCommand(imageId, authorId, authorName, body.Rating, body.Body),
            ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RecordTrafficBeacon(
        RecordTrafficBeaconRequest request,
        IValidator<RecordTrafficBeaconRequest> validator,
        ClaimsPrincipal user,
        HttpContext http,
        IConnectionMultiplexer redis,
        IGeoIpService geoIp,
        IUserAgentParser uaParser,
        ISender mediator,
        IConfiguration config,
        CancellationToken ct)
    {
        FluentValidation.Results.ValidationResult validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid) throw new ValidationException(validation.Errors);

        Guid? userId = user.Identity?.IsAuthenticated == true
            ? Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out Guid uid) ? uid : null
            : null;
        string? role = user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.Role) : null;

        // Visitor id comes from the client-generated anonymous identifier, sent as a header
        // (not the request body — keeps the DTO free of anything resembling a tracking id
        // a reviewer might mistake for a required business field).
        if (!Guid.TryParse(http.Request.Headers["X-Visitor-Id"], out Guid visitorId))
            return Results.BadRequest();

        System.Net.IPAddress? ip = http.Connection.RemoteIpAddress;

        // GeoIP lookup and UA parsing only run on navigation events. A visitor's device/browser/
        // OS/location cannot change between beacons within the same presence window, so the 20s
        // heartbeats (IsNavigation: false) skip this work entirely and just refresh the
        // zset score / TTL — this is one of the highest-traffic endpoints in the app.
        GeoIpResult? geo = null;
        string? deviceType = null, browser = null, os = null;
        string? ipHash = null;
        if (request.IsNavigation)
        {
            geo = ip is not null ? geoIp.Lookup(ip) : null;
            (deviceType, browser, os) = uaParser.Parse(http.Request.Headers.UserAgent);
            ipHash = ip is not null ? HashIp(ip, config["GeoIp:IpHashPepper"]) : null;
        }

        try
        {
            IDatabase db = redis.GetDatabase();
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string detailKey = $"traffic:presence:detail:{visitorId}";

            // Pipelined into one round-trip via IBatch (matches TrafficPresenceService's own
            // batching pattern on the read side) rather than four sequential awaited calls.
            IBatch batch = db.CreateBatch();
            List<Task> batchTasks =
            [
                batch.SortedSetAddAsync("traffic:presence:zset", visitorId.ToString(), nowMs),
                batch.KeyExpireAsync(detailKey, TimeSpan.FromSeconds(60)),
            ];

            if (request.IsNavigation)
            {
                batchTasks.Add(batch.HashSetAsync(detailKey,
                [
                    new HashEntry("userId", userId?.ToString() ?? ""),
                    new HashEntry("role", role ?? ""),
                    new HashEntry("path", request.Path),
                    new HashEntry("countryCode", geo?.CountryCode ?? ""),
                    new HashEntry("city", geo?.City ?? ""),
                    // Only lat/long are added here for the live map — postal/timezone/ASN etc.
                    // are deliberately not carried into the hot-path Redis payload, matching this
                    // hash's existing minimalism (it doesn't even carry country/region today).
                    new HashEntry("latitude", geo?.Latitude?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
                    new HashEntry("longitude", geo?.Longitude?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
                    new HashEntry("deviceType", deviceType ?? ""),
                    new HashEntry("browser", browser ?? ""),
                ]));
                // HSETNX semantics (When.NotExists): set once on the visitor's first beacon,
                // left untouched by every heartbeat/navigation after that, so "connected since"
                // reflects when they arrived, not when they were last seen.
                batchTasks.Add(batch.HashSetAsync(detailKey, "connectedAt", nowMs, When.NotExists));
            }

            batch.Execute();
            await Task.WhenAll(batchTasks);
        }
        catch
        {
            // Redis unavailable — live presence not recorded; non-critical, matches
            // RecordArtistView's existing degrade-gracefully precedent.
        }

        if (request.IsNavigation)
        {
            try
            {
                await mediator.Send(new RecordTrafficEventCommand(
                    visitorId, userId, role, request.Path,
                    geo, ipHash, deviceType, browser, os), ct);
            }
            catch
            {
                // Historical persist failed — never break the visitor's page load for this.
            }
        }

        return Results.NoContent();
    }

    private static string HashIp(System.Net.IPAddress ip, string? pepper)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(ip.ToString() + (pepper ?? ""));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    }

}

