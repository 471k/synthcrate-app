using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using StackExchange.Redis;

namespace SynthCrate.API.Extensions;

public static class RateLimitingExtensions
{
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        // Configure the global rejection code and OnRejected handler. Policies are added
        // via PostConfigure below so IConnectionMultiplexer is available from DI.
        services.AddRateLimiter(opt =>
        {
            opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            opt.OnRejected = async (ctx, ct) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                    ctx.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString();

                ctx.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                ctx.HttpContext.Response.ContentType = "application/json";
                await ctx.HttpContext.Response.WriteAsync(
                    """{"status":429,"message":"Too many requests. Please slow down."}""", ct);
            };
        });

        // PostConfigure<TDep1, TDep2> resolves both dependencies from DI at startup —
        // the correct pattern for options that depend on other services.
        services.AddOptions<RateLimiterOptions>()
            .PostConfigure<IConnectionMultiplexer, ILoggerFactory, IConfiguration>(
                (opt, redis, loggerFactory, configuration) =>
                {
                    IDatabase db = redis.GetDatabase();
                    ILogger logger = loggerFactory.CreateLogger("SynthCrate.RateLimiter");

                    //   Policy name    | Requests | Window
                    // ─────────────────────────────────────
                    //   auth           |    10    | 1 min   ← login, register, oauth, forgot-password,
                    //                                          reset-password, refresh, verify-email
                    //   public-write   |    30    | 1 min   ← review submit, artist view tracking
                    //   public-booking |    20    | 5 min   ← guest booking submit + presign — up to
                    //                                          6 images × 2 categories = 12 presign
                    //                                          calls + 1 submit is legitimate traffic;
                    //                                          8 (this policy's original limit) 429'd
                    //                                          a guest attaching more than ~7 photos —
                    //                                          found via /code-review, 2026-09-01
                    //   public-read    |   120    | 1 min   ← public catalog reads (tracks, charts, creator pages)
                    //   billing        |    20    | 1 min   ← Stripe-calling billing mutations, per user
                    //   external-api   |    60    | 1 min   ← third-party integrations, per API key

                    AddRedisPolicy(opt, db, logger, "auth", permitLimit: 10, window: TimeSpan.FromMinutes(1));
                    AddRedisPolicy(opt, db, logger, "public-write", permitLimit: 30, window: TimeSpan.FromMinutes(1));
                    AddRedisPolicy(opt, db, logger, "public-booking", permitLimit: 20, window: TimeSpan.FromMinutes(5));
                    AddRedisPolicy(opt, db, logger, "public-read", permitLimit: 120, window: TimeSpan.FromMinutes(1));
                    AddRedisPolicy(
                        opt, db, logger, "billing", permitLimit: 20, window: TimeSpan.FromMinutes(1),
                        partitionKeySelector: AuthenticatedPartitionKey);

                    // Risk-areas P3.4: upload and track-creation limits, per signed-in user (every one of these
                    // endpoints requires a creator). Values are placeholders (F5) in RateLimits:<Policy>:PermitLimit
                    // and :WindowSeconds; the defaults below apply when unset.
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "upload-presign", 10, 3600);
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "upload-complete", 20, 3600);
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "track-create", 30, 3600);

                    // D18 CV5: images (profile photo, header, release cover) get their own allowance, so a creator
                    // setting several images in one sitting doesn't use up the audio upload limits above.
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "image-presign", 30, 3600);
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "image-complete", 60, 3600);

                    // D68 (SE11): the link that confirms an email, sent again.
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "resend-verification", 5, 3600);

                    // D32 (EP1): email preview links, one per opened email. Per signed-in user, 60 an hour by default;
                    // RateLimits:preview-link overrides.
                    AddConfiguredUserPolicy(opt, db, logger, configuration, "preview-link", 60, 3600);

                    // Risk-areas P4.1: the anonymous play endpoints. Per signed-in user, else per hashed client
                    // address (never the address in clear in the Redis key). RateLimits:plays overrides the default.
                    // Risk-areas P5.3: anonymous content reports, same partitioning. RateLimits:report-create overrides.
                    IConfigurationSection reports = configuration.GetSection("RateLimits:report-create");
                    AddRedisPolicy(opt, db, logger, "report-create", reports.GetValue("PermitLimit", 10),
                        TimeSpan.FromSeconds(reports.GetValue("WindowSeconds", 3600)), partitionKeySelector: HashedClientPartitionKey);

                    // D20 (CSP5): anonymous CSP violation reports, per hashed client. RateLimits:csp-report overrides.
                    IConfigurationSection cspReports = configuration.GetSection("RateLimits:csp-report");
                    AddRedisPolicy(opt, db, logger, "csp-report", cspReports.GetValue("PermitLimit", 60),
                        TimeSpan.FromSeconds(cspReports.GetValue("WindowSeconds", 3600)), partitionKeySelector: HashedClientPartitionKey);

                    IConfigurationSection plays = configuration.GetSection("RateLimits:plays");
                    AddRedisPolicy(opt, db, logger, "plays", plays.GetValue("PermitLimit", 120),
                        TimeSpan.FromSeconds(plays.GetValue("WindowSeconds", 60)), partitionKeySelector: HashedClientPartitionKey);

                    // PD141: the anonymous preview-link endpoint. Sized like "plays" (120 a minute): one link per track
                    // started, one more if it expires mid-play, so even fast skipping through a chart stays far below
                    // it, while a bot minting links in bulk is stopped. Per IP prefix (IPv4 /24, IPv6 /48, the play
                    // pipeline's own truncation), hashed, signed in or not, so neither many accounts nor rotating
                    // addresses inside one network get more. RateLimits:preview overrides.
                    IConfigurationSection previews = configuration.GetSection("RateLimits:preview");
                    AddRedisPolicy(opt, db, logger, "preview", previews.GetValue("PermitLimit", 120),
                        TimeSpan.FromSeconds(previews.GetValue("WindowSeconds", 60)), partitionKeySelector: HashedIpPrefixPartitionKey);
                });

        return services;
    }

    // Every "billing" endpoint requires authentication, so partitioning by the NameIdentifier claim
    // (rather than IP) is both more precise and immune to many users sharing one office/NAT IP. Reads the
    // claim directly instead of resolving ICurrentUser, matching CurrentUserService's own
    // extraction logic — this callback runs inside UseRateLimiter, which Program.cs now places
    // after UseAuthentication specifically so HttpContext.User is already populated here
    // (verified empirically: with the old ordering, IsAuthenticated was still false at this
    // point for every policy, so a user-id claim would never have been present).
    private static string AuthenticatedPartitionKey(HttpContext httpContext) =>
        httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";

    /// <summary>The user id when signed in, else a SHA-256 of the client address: no address in clear in Redis.</summary>
    private static string HashedClientPartitionKey(HttpContext httpContext)
    {
        string? userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is not null) return "u:" + userId;
        string address = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return "a:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(address)));
    }

    /// <summary>A SHA-256 of the client's IP prefix (IPv4 /24, IPv6 /48): no address, nor prefix, in clear in Redis.</summary>
    internal static string HashedIpPrefixPartitionKey(HttpContext httpContext)
    {
        string prefix = SynthCrate.Application.Plays.PlayIdentity.TruncatedPrefix(httpContext.Connection.RemoteIpAddress);
        return "p:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(prefix)));
    }

    private static void AddConfiguredUserPolicy(
        RateLimiterOptions opt, IDatabase redis, ILogger logger, IConfiguration configuration,
        string policyName, int defaultPermitLimit, int defaultWindowSeconds)
    {
        IConfigurationSection section = configuration.GetSection($"RateLimits:{policyName}");
        int permitLimit = section.GetValue("PermitLimit", defaultPermitLimit);
        int windowSeconds = section.GetValue("WindowSeconds", defaultWindowSeconds);
        AddRedisPolicy(opt, redis, logger, policyName, permitLimit, TimeSpan.FromSeconds(windowSeconds),
            partitionKeySelector: AuthenticatedPartitionKey);
    }

    private static void AddRedisPolicy(
        RateLimiterOptions opt,
        IDatabase redis,
        ILogger logger,
        string policyName,
        int permitLimit,
        TimeSpan window,
        Func<HttpContext, string>? partitionKeySelector = null)
    {
        opt.AddPolicy<string>(policyName, httpContext =>
        {
            // Partition key = client IP by default. X-Forwarded-For is NOT trusted here
            // directly — ForwardedHeadersMiddleware (Program.cs) rewrites RemoteIpAddress to
            // the real client IP before this policy runs.
            string partitionKey = partitionKeySelector is not null
                ? partitionKeySelector(httpContext)
                : httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            string redisKey = $"rl:{policyName}:{partitionKey}";

            return RateLimitPartition.Get(
                partitionKey: partitionKey,
                factory: _ => new RedisFixedWindowRateLimiter(
                    redis, redisKey, permitLimit, window, logger));
        });
    }
}
