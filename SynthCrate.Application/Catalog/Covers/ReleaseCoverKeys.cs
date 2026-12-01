using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog.Covers;

/// <summary>
/// Storage keys for release covers (D18 CV3), built only from ids the server owns and fixed words: no user text, ever.
/// Every key of a release's cover sits under <see cref="OwnedPrefix"/>, which is what the replace/remove rule checks
/// before deleting the old object (the CP5 rule of D16, applied per release).
/// </summary>
public static class ReleaseCoverKeys
{
    public const string Root = "images/releases/";

    public static string OwnedPrefix(Guid releaseId) => $"{Root}{releaseId:N}/";

    /// <summary>A fresh upload id, <c>{guid:N}.{ext}</c>: what the client sends back on completion.</summary>
    public static string NewUploadId(string extension) => $"{Guid.NewGuid():N}.{extension}";

    /// <summary>The staging key for an upload id. The id is validated (hex and a known extension) before it gets here.</summary>
    public static string Incoming(Guid releaseId, string uploadId) => $"{OwnedPrefix(releaseId)}incoming/{uploadId}";

    public static string Final(Guid releaseId, string extension) => $"{OwnedPrefix(releaseId)}cover/{Guid.NewGuid():N}.{extension}";

    /// <summary>True when the key belongs to this release's cover folder (only those are deleted on replace or remove).</summary>
    public static bool IsOwnedBy(Guid releaseId, string? key) =>
        key is not null && key.StartsWith(OwnedPrefix(releaseId), StringComparison.Ordinal);
}

/// <summary>The public address of a stored cover key (CV1: keys are stored, URLs computed when mapping).</summary>
public static class ReleaseCoverUrls
{
    public static string? Of(IR2Service r2, string? coverObjectKey) =>
        string.IsNullOrEmpty(coverObjectKey) ? null : r2.GetPublicUrl(coverObjectKey);

    /// <summary>
    /// A track's cover in a public payload (CV6: tracks show their release's cover): null unless the release is publicly
    /// visible. The track's <c>Release</c> and <c>Artist</c> must be loaded.
    /// </summary>
    public static string? ForPublicTrack(IR2Service r2, Track track) =>
        CatalogVisibility.IsPubliclyVisible(track.Release, track.Artist) ? Of(r2, track.Release.CoverObjectKey) : null;
}
