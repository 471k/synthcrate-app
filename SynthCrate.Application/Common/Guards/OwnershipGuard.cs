using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Guards;

/// <summary>
/// "A user may act only on what they own." SynthCrate has one global catalog (P2): no tenant filter scopes a caller
/// to anything, so every handler that writes an owned row, or reads a non-public one, checks ownership here.
///
/// Rules:
/// - **404, never 403.** A row that does not exist and a row someone else owns answer the same NotFoundException,
///   so ids cannot be probed.
/// - **Admin passes.** The "admin" role acts on any row.
/// - **No reliance on a query filter.** Ownership is compared explicitly against the row's owner user id. The
///   template's ArtistOwnershipGuard relied on the tenant filter to scope a caller to their studio first and let any
///   studio owner through; both assumptions went with tenancy.
/// </summary>
public static class OwnershipGuard
{
    public const string AdminRole = "admin";

    public static bool IsAdmin(ICurrentUser user) =>
        string.Equals(user.Role, AdminRole, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Throws NotFoundException unless the caller is an admin or <paramref name="ownerUserId"/> is the caller.
    /// <paramref name="row"/> null (the row does not exist) throws the same exception.
    /// </summary>
    public static T EnsureOwned<T>(T? row, Func<T, Guid?> ownerUserId, ICurrentUser user, string entityName, object id)
        where T : class
    {
        if (row is null) throw new NotFoundException(entityName, id);
        if (IsAdmin(user)) return row;

        Guid? owner = ownerUserId(row);
        if (owner is null || owner.Value == Guid.Empty || owner.Value != user.UserId)
            throw new NotFoundException(entityName, id);
        return row;
    }

    /// <summary>
    /// Loads the artist <paramref name="artistId"/> from <paramref name="artists"/> (pass a query with any Include
    /// the caller needs) and returns it when the caller owns it (Artist.UserId) or is an admin.
    /// </summary>
    public static async Task<Artist> LoadOwnedArtistAsync(
        IQueryable<Artist> artists, Guid artistId, ICurrentUser user, CancellationToken ct)
    {
        Artist? artist = await artists.FirstOrDefaultAsync(a => a.Id == artistId, ct);
        return EnsureOwned(artist, a => a.UserId, user, nameof(Artist), artistId);
    }

    /// <summary>
    /// <see cref="LoadOwnedArtistAsync"/> when only the check is needed, not the row.
    /// </summary>
    public static Task EnsureOwnsArtistAsync(IAppDbContext db, Guid artistId, ICurrentUser user, CancellationToken ct) =>
        LoadOwnedArtistAsync(db.Artists, artistId, user, ct);
}
