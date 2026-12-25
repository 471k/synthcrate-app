using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// D68 (SE4): one key per ended session, <c>session:ended:{id}</c>, that expires with the last access token the session
/// could still have. Warnings name the exception's type only: StackExchange.Redis messages can include the key.
/// </summary>
public class RedisEndedSessionMarks(
    IConnectionMultiplexer redis, IConfiguration configuration, ILogger<RedisEndedSessionMarks> logger) : IEndedSessionMarks
{
    /// <summary>Longer than the token by this much, so a clock a little behind can't outlive the mark.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    private TimeSpan Ttl => TimeSpan.FromMinutes(configuration.GetValue<int?>("Jwt:AccessTokenExpiryMinutes") ?? 15) + Margin;

    public async Task MarkAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct)
    {
        try
        {
            IDatabase db = redis.GetDatabase();
            await Task.WhenAll(sessionIds.Select(id => db.StringSetAsync(Key(id), "1", Ttl)));
        }
        catch (Exception ex) when (IsRedisFailure(ex))
        {
            logger.LogWarning(
                "Redis unavailable: {Count} ended session(s) not marked, so their access tokens work until they expire ({RedisExceptionType})",
                sessionIds.Count, ex.GetType().Name);
        }
    }

    public async Task<bool> IsEndedAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            // Asked first: a command sent while disconnected waits for its timeout, on every signed-in request.
            if (!redis.IsConnected)
            {
                logger.LogWarning("Redis unavailable: an access token was accepted without checking that its session is still open");
                return false;
            }
            return await redis.GetDatabase().KeyExistsAsync(Key(sessionId));
        }
        catch (Exception ex) when (IsRedisFailure(ex))
        {
            logger.LogWarning(
                "Redis unavailable: an access token was accepted without checking that its session is still open ({RedisExceptionType})",
                ex.GetType().Name);
            return false;
        }
    }

    public static string Key(Guid sessionId) => $"session:ended:{sessionId:N}";

    // RedisTimeoutException is a TimeoutException, not a RedisException.
    private static bool IsRedisFailure(Exception ex) => ex is RedisException or RedisTimeoutException or ObjectDisposedException;
}
