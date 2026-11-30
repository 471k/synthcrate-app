using Amazon.S3;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// Where audio objects live (PD4): the bucket name, and whether it is the public bucket (the Development and Testing
/// fallback, PB1). Registered as a singleton so the public bucket's guard knows
/// whether audio keys there are expected.
/// </summary>
public sealed record AudioStoragePlacement(string BucketName, bool SharesPublicBucket)
{
    /// <summary>R2 isn't configured at all: no bucket, nothing shared.</summary>
    public static readonly AudioStoragePlacement NotConfigured = new(string.Empty, false);
}

/// <summary>
/// <see cref="IAudioStorage"/> on the private audio bucket. Composes an <see cref="R2Service"/> whose options name only
/// the audio bucket, with an EMPTY public URL: even if a public-URL method were reachable it couldn't point at a public
/// address, and none is reachable, because the interface has none. Built on the "r2-audio" S3 client (PB2).
/// </summary>
public sealed class R2AudioStorage : IAudioStorage
{
    private readonly R2Service _bucket;

    public R2AudioStorage(IAmazonS3 audioS3, AudioStoragePlacement placement, ILogger<R2AudioStorage> logger)
    {
        _bucket = new R2Service(audioS3, Options.Create(new R2Options { BucketName = placement.BucketName }));
        // Once per process: this is a singleton. The bucket name isn't a secret, but it isn't needed in the log either.
        if (placement.SharesPublicBucket)
            logger.LogWarning("Audio is stored in the public bucket; set CloudflareR2:AudioBucketName (Development/Testing fallback, PB1)");
    }

    public bool IsConfigured => true;

    public async Task<string> GeneratePresignedUploadUrlAsync(string objectKey, string contentType, CancellationToken ct)
    {
        (string uploadUrl, _) = await _bucket.GeneratePresignedUploadUrlAsync(objectKey, contentType, ct);
        return uploadUrl;
    }

    public Task<string> GeneratePresignedReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken ct) =>
        _bucket.GeneratePresignedReadUrlAsync(objectKey, ttl, ct);

    public Task<R2ObjectStat?> HeadAsync(string objectKey, CancellationToken ct) => _bucket.HeadAsync(objectKey, ct);

    public Task<byte[]> ReadPrefixAsync(string objectKey, int length, CancellationToken ct) =>
        _bucket.ReadPrefixAsync(objectKey, length, ct);

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct) =>
        _bucket.CopyAsync(sourceKey, destinationKey, ct);

    public Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct) => _bucket.OpenReadAsync(objectKey, ct);

    public Task DeleteAsync(string objectKey, CancellationToken ct) => _bucket.DeleteAsync(objectKey, ct);

    public Task<IReadOnlyList<R2ObjectInfo>> ListByPrefixAsync(string prefix, CancellationToken ct) =>
        _bucket.ListByPrefixAsync(prefix, ct);
}

/// <summary>
/// R2 isn't configured: every call throws "Cloudflare R2 is not configured.", like <see cref="NullR2Service"/>, except
/// the two the cleanup paths need to survive an R2-less environment (an empty listing, a no-op delete).
/// </summary>
internal sealed class NullAudioStorage : IAudioStorage
{
    private const string NotConfiguredMessage = "Cloudflare R2 is not configured.";

    public bool IsConfigured => false;

    public Task<string> GeneratePresignedUploadUrlAsync(string objectKey, string contentType, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    public Task<string> GeneratePresignedReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    public Task<R2ObjectStat?> HeadAsync(string objectKey, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    public Task<byte[]> ReadPrefixAsync(string objectKey, int length, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    public Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct)
        => throw new InvalidOperationException(NotConfiguredMessage);

    // Same as NullR2Service: no R2, so no object to delete and nothing to list; the hourly cleanup job keeps running.
    public Task DeleteAsync(string objectKey, CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<R2ObjectInfo>> ListByPrefixAsync(string prefix, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<R2ObjectInfo>>(Array.Empty<R2ObjectInfo>());
}
