using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Guards;

/// <summary>
/// Ownership of tracks and releases (risk-areas P1.4), built on <see cref="OwnershipGuard"/>: the owner is the
/// creator profile's account (<c>Artist.UserId</c>); 404 for a missing row and for someone else's; admin passes. A
/// profile detached from a deleted account has no owner, so only an admin can act on its rows.
///
/// Also the write rule for creators: a suspended creator can neither create nor edit tracks or releases, nor upload
/// (Decisions Log 2026-11-27). The refusal is a 403 naming the suspension: the caller is acting on their own rows,
/// so there is nothing to hide by answering 404.
/// </summary>
public static class CatalogOwnershipGuard
{
    public const string SuspendedMessage =
        "Your creator account is suspended, so you can't create, edit or upload anything right now.";

    /// <summary>Loads the track with its release and creator when the caller owns it or is an admin.</summary>
    public static async Task<Track> LoadOwnedTrackAsync(IAppDbContext db, Guid trackId, ICurrentUser user, CancellationToken ct)
    {
        Track? track = await db.Tracks
            .Include(t => t.Release)
            .Include(t => t.Artist)
            .FirstOrDefaultAsync(t => t.Id == trackId, ct);
        return OwnershipGuard.EnsureOwned(track, t => t.Artist.UserId, user, nameof(Track), trackId);
    }

    /// <summary>Loads the release with its creator when the caller owns it or is an admin.</summary>
    public static async Task<Release> LoadOwnedReleaseAsync(IAppDbContext db, Guid releaseId, ICurrentUser user, CancellationToken ct)
    {
        Release? release = await db.Releases
            .Include(r => r.Artist)
            .FirstOrDefaultAsync(r => r.Id == releaseId, ct);
        return OwnershipGuard.EnsureOwned(release, r => r.Artist.UserId, user, nameof(Release), releaseId);
    }

    /// <summary>
    /// The caller's own creator profile, for a create. 404 when the caller has none (an admin or listener without a
    /// profile); 403 when it is suspended.
    /// </summary>
    public static async Task<Artist> LoadCallersWritableArtistAsync(IAppDbContext db, ICurrentUser user, CancellationToken ct)
    {
        Artist? artist = await db.Artists.FirstOrDefaultAsync(a => a.UserId == user.UserId, ct);
        if (artist is null) throw new NotFoundException(nameof(Artist), user.UserId);
        EnsureNotSuspended(artist, user);
        return artist;
    }

    /// <summary>
    /// Refuses a write by a suspended creator to their own work. An admin acting on a suspended creator's rows is not
    /// refused (moderation and support need that).
    /// </summary>
    public static void EnsureNotSuspended(Artist owner, ICurrentUser user)
    {
        if (owner.IsSuspended && !OwnershipGuard.IsAdmin(user))
            throw new ForbiddenException(SuspendedMessage);
    }
}
