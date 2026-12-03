using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using SynthCrate.Application.Plays;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// Describes the current request for play counting (risk-areas P4.2). The remote address and user agent are read
/// here and never leave: the IP is truncated (/24, /48) and HMAC'd with the pepper, the user agent becomes its class.
/// No cookie is read while <c>Plays:UseDeviceCookie</c> is off (F19).
/// </summary>
public class HttpPlayClientContext(IHttpContextAccessor accessor, IOptions<PlayOptions> options) : IPlayClientContext
{
    public const string DeviceCookieName = "sc_did";

    public PlayClient? Describe()
    {
        PlayOptions opts = options.Value;
        HttpContext? http = accessor.HttpContext;
        if (http is null || string.IsNullOrWhiteSpace(opts.HashPepper)) return null;

        byte[] pepper = Convert.FromBase64String(opts.HashPepper);
        IPAddress? ip = http.Connection.RemoteIpAddress;
        UaClass uaClass = PlayIdentity.Classify(http.Request.Headers.UserAgent.ToString());
        string ipHash = PlayIdentity.IpPrefixHash(ip, pepper);
        string? cookieId = opts.UseDeviceCookie ? http.Request.Cookies[DeviceCookieName] : null;
        string deviceHash = PlayIdentity.DeviceHash(ipHash, uaClass, pepper, opts.UseDeviceCookie, cookieId);
        return new PlayClient(ipHash, deviceHash, uaClass, opts.PepperVersion);
    }
}

/// <summary>The public catalog cache (risk-areas P5.4, P6) on <see cref="IDistributedCache"/>: Redis in every deployed environment.</summary>
public class DistributedCatalogCache(IDistributedCache cache) : SynthCrate.Application.Catalog.ICatalogCache
{
    public Task<string?> GetAsync(string key, CancellationToken ct) => cache.GetStringAsync(key, ct);

    public Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken ct) =>
        cache.SetStringAsync(key, value, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);

    public async Task RemoveAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        foreach (string key in keys.Distinct()) await cache.RemoveAsync(key, ct);
    }
}

/// <summary>Single use for email preview links (D32, EP3): <c>SET NX</c> with the link's TTL, in Redis, never in memory.</summary>
public class RedisNotificationPreviewReplayStore(IConnectionMultiplexer redis) : INotificationPreviewReplayStore
{
    public async Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync($"notifications:preview:{tokenId:N}", "1", ttl, When.NotExists);
}

/// <summary>Single use for play tokens (risk-areas P4.1): <c>SET NX</c> with the token's TTL, in Redis, never in memory.</summary>
public class RedisPlayTokenReplayStore(IConnectionMultiplexer redis) : IPlayTokenReplayStore
{
    public async Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync($"plays:token:{tokenId:N}", "1", ttl, When.NotExists);
}
