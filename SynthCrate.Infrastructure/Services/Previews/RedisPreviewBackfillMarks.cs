using StackExchange.Redis;
using SynthCrate.Application.Previews;

namespace SynthCrate.Infrastructure.Services.Previews;

/// <summary>
/// <see cref="IPreviewBackfillMarks"/> in Redis, never in memory, so the marks hold across API replicas and restarts:
/// one key per track, <c>preview:backfill:{trackId:N}</c>, value <c>1</c>, which expires by itself.
/// </summary>
public sealed class RedisPreviewBackfillMarks(IConnectionMultiplexer redis) : IPreviewBackfillMarks
{
    internal static string Key(Guid trackId) => $"preview:backfill:{trackId:N}";

    public async Task<IReadOnlySet<Guid>> FindRecentAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new HashSet<Guid>();
        Guid[] asked = ids.ToArray();
        RedisValue[] values = await redis.GetDatabase().StringGetAsync(asked.Select(id => (RedisKey)Key(id)).ToArray());
        return asked.Where((_, i) => !values[i].IsNull).ToHashSet();
    }

    public async Task MarkAsync(IReadOnlyCollection<Guid> ids, TimeSpan ttl, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        await Task.WhenAll(ids.Select(id => db.StringSetAsync(Key(id), "1", ttl)));
    }
}
