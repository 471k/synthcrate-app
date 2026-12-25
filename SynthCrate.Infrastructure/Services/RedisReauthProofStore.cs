using System.Security.Cryptography;
using System.Text;
using StackExchange.Redis;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// D51 (AS3, AS4, AS10): account-confirmation state in Redis, never in memory, so it holds across API replicas.
/// <list type="bullet">
/// <item>A nonce is one key with the nonce's TTL; using it is one <c>DEL</c>, which is true for exactly one caller.</item>
/// <item>A link's single use is <c>SET NX</c> on its token id, as the email preview links' (D32).</item>
/// <item>A counter is <c>INCR</c> with the window's expiry set on the first count; a lockout is one key with its TTL.</item>
/// </list>
/// Keys hold the user id, the action and a SHA-256 of the nonce: never the nonce, an email or a token. The sign-in
/// counters (D68) hold hashes only.
/// </summary>
public class RedisReauthProofStore(IConnectionMultiplexer redis) : IReauthProofStore
{
    private const string Prefix = "account:reauth";

    public async Task SaveNonceAsync(Guid userId, string action, string nonce, TimeSpan ttl, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync(NonceKey(userId, action, nonce), "1", ttl);

    public async Task<bool> TryConsumeNonceAsync(Guid userId, string action, string nonce, CancellationToken ct) =>
        await redis.GetDatabase().KeyDeleteAsync(NonceKey(userId, action, nonce));

    public async Task<bool> TryConsumeLinkAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync($"{Prefix}:link:{tokenId:N}", "1", ttl, When.NotExists);

    public Task<long> IncrementAsync(string counter, Guid userId, TimeSpan window, CancellationToken ct) =>
        IncrementAsync(counter, userId.ToString("N"), window, ct);

    public Task ResetAsync(string counter, Guid userId, CancellationToken ct) => ResetAsync(counter, userId.ToString("N"), ct);

    public Task<TimeSpan?> WindowRemainingAsync(string counter, Guid userId, CancellationToken ct) =>
        WindowRemainingAsync(counter, userId.ToString("N"), ct);

    public async Task<long> IncrementAsync(string counter, string key, TimeSpan window, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        string counterKey = CounterKey(counter, key);
        long count = await db.StringIncrementAsync(counterKey);
        // Set on the first count, and again if a key ever lost its expiry: a counter must never count forever.
        if (count == 1 || await db.KeyTimeToLiveAsync(counterKey) is null) await db.KeyExpireAsync(counterKey, window);
        return count;
    }

    // One script, because DECR on a key that has just expired would create it again, at -1 and without an expiry.
    public async Task DecrementAsync(string counter, string key, CancellationToken ct) =>
        await redis.GetDatabase().ScriptEvaluateAsync(
            "if redis.call('EXISTS', KEYS[1]) == 1 then return redis.call('DECR', KEYS[1]) end return 0",
            [CounterKey(counter, key)]);

    public async Task<long> CountAsync(string counter, string key, CancellationToken ct) =>
        (long?)await redis.GetDatabase().StringGetAsync(CounterKey(counter, key)) ?? 0;

    public async Task ResetAsync(string counter, string key, CancellationToken ct) =>
        await redis.GetDatabase().KeyDeleteAsync(CounterKey(counter, key));

    public async Task<TimeSpan?> WindowRemainingAsync(string counter, string key, CancellationToken ct) =>
        await redis.GetDatabase().KeyTimeToLiveAsync(CounterKey(counter, key));

    public async Task LockOutAsync(Guid userId, TimeSpan duration, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync(LockoutKey(userId), "1", duration);

    public async Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct) =>
        await redis.GetDatabase().KeyTimeToLiveAsync(LockoutKey(userId));

    private static string NonceKey(Guid userId, string action, string nonce) =>
        $"{Prefix}:nonce:{userId:N}:{action}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)))}";

    private static string CounterKey(string counter, string key) => $"{Prefix}:{counter}:{key}";

    private static string LockoutKey(Guid userId) => $"{Prefix}:lockout:{userId:N}";
}
