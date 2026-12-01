using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Images;

/// <summary>An upload that passed every check and now sits at its final key.</summary>
public record VerifiedImage(string FinalKey, SniffedImage Type, long SizeBytes);

/// <summary>
/// The completion steps every image upload to the public bucket shares (D16's pipeline, extracted in D18 CV2): size
/// from a HEAD, type from the first bytes and matched against the declared extension, EXIF refused, then copy to the
/// final key and delete the staging object. Every refusal deletes the staging object first and answers 422
/// (<see cref="BusinessRuleViolationException"/>, CP9). Callers own the ownership check, the column and the audit.
/// </summary>
public static class PublicImageUpload
{
    /// <summary>
    /// Verifies the staged object and promotes it to <paramref name="finalKeyFor"/>(extension). The caller logs each
    /// refusal through <paramref name="logRefusal"/> with its own structured properties; the reason codes are
    /// <c>not_received</c>, <c>empty</c>, <c>too_big</c>, <c>unsupported_type</c>, <c>type_mismatch</c> and <c>exif</c>.
    /// </summary>
    public static async Task<VerifiedImage> VerifyAndPromoteAsync(
        IR2Service r2,
        string stagingKey,
        string expectedExtension,
        long maxBytes,
        Func<string, string> finalKeyFor,
        Action<string> logRefusal,
        CancellationToken ct)
    {
        R2ObjectStat? stat = await r2.HeadAsync(stagingKey, ct);
        if (stat is null)
        {
            logRefusal("not_received");
            throw new BusinessRuleViolationException(ImageUploadMessages.NotReceived);
        }

        if (stat.SizeBytes == 0)
            await RefuseAsync(r2, stagingKey, logRefusal, "empty", ImageUploadMessages.UnsupportedType, ct);
        if (stat.SizeBytes > maxBytes)
            await RefuseAsync(r2, stagingKey, logRefusal, "too_big", ImageUploadMessages.TooBig(stat.SizeBytes, maxBytes), ct);

        byte[] head = await r2.ReadPrefixAsync(stagingKey, ImageSniffer.PrefixLength, ct);
        SniffedImage? type = ImageSniffer.Sniff(head);
        if (type is null)
            await RefuseAsync(r2, stagingKey, logRefusal, "unsupported_type", ImageUploadMessages.UnsupportedType, ct);
        if (type!.Extension != expectedExtension) // RefuseAsync always throws, so type is set here
            await RefuseAsync(r2, stagingKey, logRefusal, "type_mismatch", ImageUploadMessages.UnsupportedType, ct);
        if (ImageSniffer.ContainsLocationOrCameraMetadata(head))
            await RefuseAsync(r2, stagingKey, logRefusal, "exif", ImageUploadMessages.HasMetadata, ct);

        string finalKey = finalKeyFor(type.Extension);
        await r2.CopyAsync(stagingKey, finalKey, ct);
        await r2.DeleteAsync(stagingKey, ct);
        return new VerifiedImage(finalKey, type, stat.SizeBytes);
    }

    /// <summary>The extension part of an upload id (<c>{32 hex}.{ext}</c>, already validated).</summary>
    public static string ExtensionOf(string uploadId) => uploadId[(uploadId.LastIndexOf('.') + 1)..];

    /// <summary>
    /// CP5 / CV3: deletes a replaced or removed object at once, but only when its key sits under
    /// <paramref name="prefix"/> (the owner's own image folder). Accepts a stored public URL (profile images) or a bare
    /// key (covers). Anything else (an external URL, another owner's key, an older layout) is left to the orphan sweep.
    /// </summary>
    public static async Task DeleteIfUnderPrefixAsync(IR2Service r2, string prefix, string? keyOrUrl, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(keyOrUrl)) return;
        string? fromUrl = r2.TryGetObjectKey(keyOrUrl);
        string key = string.IsNullOrEmpty(fromUrl) ? keyOrUrl : fromUrl;
        if (key.StartsWith(prefix, StringComparison.Ordinal)) await r2.DeleteAsync(key, ct);
    }

    private static async Task RefuseAsync(
        IR2Service r2, string stagingKey, Action<string> logRefusal, string reason, string message, CancellationToken ct)
    {
        await r2.DeleteAsync(stagingKey, ct);
        logRefusal(reason);
        throw new BusinessRuleViolationException(message);
    }
}
