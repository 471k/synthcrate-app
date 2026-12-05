using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Guards;

/// <summary>
/// PD75 (a), Phi 2026-12-05: while a release is taken down by moderation, its owner can't change it or its tracks
/// (rename, cover change or removal, adding a track, a track's title or genre, provenance, publishing, audio upload).
/// The same lock applies to a track that is itself taken down on a release that isn't (Desktop's reading of PD75, see
/// the Decisions Log). Admins pass. The lock lifts when the status changes: an upheld appeal or an admin restore.
///
/// Call it after <see cref="CatalogOwnershipGuard"/> (anyone else still gets 404) and the suspension check, and before
/// any storage call or state change, so a refused write leaves nothing behind.
/// </summary>
public static class CatalogModerationLock
{
    // Placeholder wording until Marketing reviews it (copy-placeholders).
    public const string TakenDownMessage =
        "This release was taken down by moderation, so it can't be changed. You can appeal the decision from Moderation notices.";

    /// <summary>409 when the release, or the given track, is taken down and the caller isn't an admin.</summary>
    public static void EnsureNotTakenDown(Release release, Track? track, ICurrentUser user)
    {
        if (OwnershipGuard.IsAdmin(user)) return;
        if (release.Status == ReleaseStatus.TakenDown || track?.Status == TrackStatus.TakenDown)
            throw new ConflictException(TakenDownMessage);
    }

    /// <summary>The track's own status and its release's (the track must be loaded with its release).</summary>
    public static void EnsureNotTakenDown(Track track, ICurrentUser user) => EnsureNotTakenDown(track.Release, track, user);
}
