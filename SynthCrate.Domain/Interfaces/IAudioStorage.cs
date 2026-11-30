namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Storage for audio objects only: incoming uploads (<c>audio/incoming/</c>) and originals (<c>audio/original/</c>),
/// kept in their own private bucket (PD4, 2026-11-30). Images, profile pictures and sitemaps stay on
/// <see cref="IR2Service"/> and the public bucket.
/// <para>
/// Deliberately has <b>no member that returns or builds a public URL</b>: "originals are never served publicly" holds
/// by construction, because no code path that holds this interface can produce a public link to audio. Clients get
/// short-lived presigned URLs on the S3 endpoint (an upload PUT, or a read for the AI-detection vendor); everything
/// else reads through the server. A test fails if a member whose name contains "Public" is ever added.
/// </para>
/// </summary>
public interface IAudioStorage
{
    /// <summary>False when Cloudflare R2 isn't configured: every operation then throws, like the public bucket's.</summary>
    bool IsConfigured { get; }

    /// <summary>A presigned PUT for <paramref name="objectKey"/> (15 minutes). Returns the upload URL only.</summary>
    Task<string> GeneratePresignedUploadUrlAsync(string objectKey, string contentType, CancellationToken ct);

    /// <summary>A presigned GET that expires after <paramref name="ttl"/>. Never log it.</summary>
    Task<string> GeneratePresignedReadUrlAsync(string objectKey, TimeSpan ttl, CancellationToken ct);

    /// <summary>The object's size and ETag from a HEAD request, or null when no object has that key.</summary>
    Task<R2ObjectStat?> HeadAsync(string objectKey, CancellationToken ct);

    /// <summary>The first <paramref name="length"/> bytes (a ranged GET), for content sniffing; fewer when the object is shorter.</summary>
    Task<byte[]> ReadPrefixAsync(string objectKey, int length, CancellationToken ct);

    /// <summary>Server-side copy inside the audio bucket (no download).</summary>
    Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct);

    /// <summary>A read stream over the whole object, for hashing without loading it into memory. The caller disposes it.</summary>
    Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct);

    /// <summary>Permanently deletes an object by key.</summary>
    Task DeleteAsync(string objectKey, CancellationToken ct);

    /// <summary>Every object under the prefix, across all result pages.</summary>
    Task<IReadOnlyList<R2ObjectInfo>> ListByPrefixAsync(string prefix, CancellationToken ct);
}
