using System.Collections.Concurrent;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// The private audio bucket's fake (PD4): objects live in memory, like <see cref="InMemoryR2Service"/>. A presign records
/// the key; a test then "uploads" bytes with <see cref="Put"/>, as a client's PUT would. Nothing here enforces size or
/// type, so the completion checks are what the tests exercise.
/// </summary>
public sealed class InMemoryAudioStorage : IAudioStorage
{
    private readonly ConcurrentDictionary<string, (byte[] Data, DateTime LastModified)> _objects = new();

    public List<string> PresignedKeys { get; } = [];
    public IReadOnlyCollection<string> Keys => _objects.Keys.ToList();

    public void Put(string key, byte[] data, DateTime? lastModified = null) =>
        _objects[key] = (data, lastModified ?? DateTime.UtcNow);

    public bool Exists(string key) => _objects.ContainsKey(key);

    public bool IsConfigured => true;

    public Task<string> GeneratePresignedUploadUrlAsync(string objectKey, string contentType, CancellationToken ct)
    {
        lock (PresignedKeys) PresignedKeys.Add(objectKey);
        return Task.FromResult($"https://audio.r2.test/{objectKey}?signed");
    }

    public Task<string> GeneratePresignedReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken ct) =>
        Task.FromResult($"https://audio.r2.test/{objectKey}?signed");

    public Task<R2ObjectStat?> HeadAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(_objects.TryGetValue(objectKey, out var o) ? new R2ObjectStat(o.Data.Length, "etag") : null);

    public Task<byte[]> ReadPrefixAsync(string objectKey, int length, CancellationToken ct) =>
        Task.FromResult(_objects[objectKey].Data.Take(length).ToArray());

    public Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult<Stream>(new MemoryStream(_objects[objectKey].Data, writable: false));

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct)
    {
        _objects[destinationKey] = _objects[sourceKey];
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        _objects.TryRemove(objectKey, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<R2ObjectInfo>> ListByPrefixAsync(string prefix, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<R2ObjectInfo>>(_objects
            .Where(kv => kv.Key.StartsWith(prefix, StringComparison.Ordinal))
            .Select(kv => new R2ObjectInfo(kv.Key, kv.Value.LastModified, kv.Value.Data.Length)).ToList());
}
