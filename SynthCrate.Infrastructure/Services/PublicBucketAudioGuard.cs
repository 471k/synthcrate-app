using Microsoft.Extensions.Logging;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// Private audio bucket P3 (PD4): logs one Warning each time an <c>audio/</c> key or prefix reaches the PUBLIC bucket's
/// <see cref="R2Service"/>, which means some code path bypassed <c>IAudioStorage</c>. Never throws: in the Development and
/// Testing fallback (PB1) audio really does live in the public bucket, and then this stays silent. The log carries the
/// key's prefix only (<c>audio/original/</c>), never the full key.
/// </summary>
public sealed class PublicBucketAudioGuard(AudioStoragePlacement placement, ILogger<PublicBucketAudioGuard> logger)
{
    private const string AudioPrefix = "audio/";

    public void Check(string keyOrPrefix)
    {
        if (placement.SharesPublicBucket) return;
        if (!keyOrPrefix.StartsWith(AudioPrefix, StringComparison.OrdinalIgnoreCase)) return;
        logger.LogWarning("Audio key on the public bucket ({KeyPrefix}); audio goes through IAudioStorage", PrefixOf(keyOrPrefix));
    }

    /// <summary>"audio/original/abc/def.flac" → "audio/original/"; "audio/x" → "audio/".</summary>
    internal static string PrefixOf(string key)
    {
        int second = key.IndexOf('/', AudioPrefix.Length);
        return second < 0 ? AudioPrefix : key[..(second + 1)];
    }
}
