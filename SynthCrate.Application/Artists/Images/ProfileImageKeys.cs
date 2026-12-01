namespace SynthCrate.Application.Artists.Images;

/// <summary>
/// Storage keys for profile images (CP3, D16), built only from ids the server owns and fixed words. No user text,
/// ever. Every key of a creator's images sits under <see cref="OwnedPrefix"/>, which is what CP5 checks before deleting
/// a replaced image.
/// </summary>
public static class ProfileImageKeys
{
    public const string Root = "images/creators/";

    public static string OwnedPrefix(Guid artistId) => $"{Root}{artistId:N}/";

    /// <summary>A fresh upload id, <c>{guid:N}.{ext}</c>: what the client sends back on completion.</summary>
    public static string NewUploadId(string extension) => $"{Guid.NewGuid():N}.{extension}";

    /// <summary>The staging key for an upload id. The id is validated (hex and a known extension) before it gets here.</summary>
    public static string Incoming(Guid artistId, string uploadId) => $"{OwnedPrefix(artistId)}incoming/{uploadId}";

    public static string Final(Guid artistId, ProfileImageKind kind, string extension) =>
        $"{OwnedPrefix(artistId)}{Folder(kind)}/{Guid.NewGuid():N}.{extension}";

    /// <summary>True when the key belongs to this creator's profile images (CP5: only those are deleted on replace).</summary>
    public static bool IsOwnedBy(Guid artistId, string? key) =>
        key is not null && key.StartsWith(OwnedPrefix(artistId), StringComparison.Ordinal);

    private static string Folder(ProfileImageKind kind) => kind switch
    {
        ProfileImageKind.Photo => "photo",
        ProfileImageKind.Header => "header",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
