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
/// Keys hold the user id, the action and a SHA-256 of the nonce: never the nonce, an email or a token.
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

    public async Task<long> IncrementAsync(string counter, Guid userId, TimeSpan window, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        string key = CounterKey(counter, userId);
        long count = await db.StringIncrementAsync(key);
        // Set on the first count, and again if a key ever lost its expiry: a counter must never count forever.
        if (count == 1 || await db.KeyTimeToLiveAsync(key) is null) await db.KeyExpireAsync(key, window);
        return count;
    }

    public async Task ResetAsync(string counter, Guid userId, CancellationToken ct) =>
        await redis.GetDatabase().KeyDeleteAsync(CounterKey(counter, userId));

    public async Task<TimeSpan?> WindowRemainingAsync(string counter, Guid userId, CancellationToken ct) =>
        await redis.GetDatabase().KeyTimeToLiveAsync(CounterKey(counter, userId));

    public async Task LockOutAsync(Guid userId, TimeSpan duration, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync(LockoutKey(userId), "1", duration);

    public async Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct) =>
        await redis.GetDatabase().KeyTimeToLiveAsync(LockoutKey(userId));

    private static string NonceKey(Guid userId, string action, string nonce) =>
        $"{Prefix}:nonce:{userId:N}:{action}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)))}";

    private static string CounterKey(string counter, Guid userId) => $"{Prefix}:{counter}:{userId:N}";

    private static string LockoutKey(Guid userId) => $"{Prefix}:lockout:{userId:N}";
}
