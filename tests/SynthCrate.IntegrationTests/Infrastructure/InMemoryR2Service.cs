using System.Collections.Concurrent;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// A storage fake for the upload tests (risk-areas P3): objects live in memory. A presign records the key; a test
/// then "uploads" bytes with <see cref="Put"/>, as a client's PUT to R2 would. Nothing here enforces size or type,
/// exactly like R2 is assumed not to, so the completion checks are what the tests exercise.
/// </summary>
/// <para>
/// With <c>rejectAudioKeys</c> it is the strict public bucket of the private-audio-bucket tests (PD4): any call that names
/// an <c>audio/</c> key or prefix throws, so a test fails if audio ever reaches <see cref="IR2Service"/> instead of
/// <see cref="IAudioStorage"/>.
/// </para>
public sealed class InMemoryR2Service(bool rejectAudioKeys = false) : IR2Service
{
    private readonly ConcurrentDictionary<string, (byte[] Data, DateTime LastModified)> _objects = new();

    private string Check(string keyOrPrefix) =>
        rejectAudioKeys && keyOrPrefix.StartsWith("audio/", StringComparison.Ordinal)
            ? throw new InvalidOperationException($"Audio key on the public bucket: {keyOrPrefix}")
            : keyOrPrefix;

    public List<string> PresignedKeys { get; } = [];
    public IReadOnlyCollection<string> Keys => _objects.Keys.ToList();

    public void Put(string key, byte[] data, DateTime? lastModified = null) =>
        _objects[Check(key)] = (data, lastModified ?? DateTime.UtcNow);

    public bool Exists(string key) => _objects.ContainsKey(key);

    public Task<(string UploadUrl, string PublicUrl)> GeneratePresignedUploadUrlAsync(string objectKey, string contentType, CancellationToken ct)
    {
        lock (PresignedKeys) PresignedKeys.Add(Check(objectKey));
        return Task.FromResult(($"https://r2.test/{objectKey}?signed", $"https://cdn.test/{objectKey}"));
    }

    public Task<R2ObjectStat?> HeadAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(_objects.TryGetValue(Check(objectKey), out var o) ? new R2ObjectStat(o.Data.Length, "etag") : null);

    public Task<byte[]> ReadPrefixAsync(string objectKey, int length, CancellationToken ct) =>
        Task.FromResult(_objects[Check(objectKey)].Data.Take(length).ToArray());

    public Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult<Stream>(new MemoryStream(_objects[Check(objectKey)].Data, writable: false));

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct)
    {
        _objects[Check(destinationKey)] = _objects[Check(sourceKey)];
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        _objects.TryRemove(Check(objectKey), out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<R2ObjectInfo>> ListByPrefixAsync(string prefix, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<R2ObjectInfo>>(_objects
            .Where(kv => kv.Key.StartsWith(Check(prefix), StringComparison.Ordinal))
            .Select(kv => new R2ObjectInfo(kv.Key, kv.Value.LastModified, kv.Value.Data.Length)).ToList());

    public Task<IReadOnlyList<R2ObjectInfo>> ListAllExceptAsync(IReadOnlyCollection<string> skippedTopLevelFolders, CancellationToken ct) =>
        ListByPrefixAsync(string.Empty, ct);

    public Task<string> GeneratePresignedReadUrlAsync(string fileUrl, CancellationToken ct) => Task.FromResult(Check(fileUrl));
    public Task<string> GeneratePresignedReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken ct) => Task.FromResult(Check(objectKey));
    public bool IsR2Url(string url) => url.StartsWith("https://cdn.test/", StringComparison.Ordinal);
    public Task UploadAsync(string objectKey, byte[] data, string contentType, CancellationToken ct) { Put(objectKey, data); return Task.CompletedTask; }
    public string GetPublicUrl(string objectKey) => $"https://cdn.test/{Check(objectKey)}";
    public IReadOnlyList<string> GetKnownPublicUrls(string objectKey) => [GetPublicUrl(objectKey)];
    public string? TryGetObjectKey(string storedUrl) => IsR2Url(storedUrl) ? storedUrl["https://cdn.test/".Length..] : null;
}
