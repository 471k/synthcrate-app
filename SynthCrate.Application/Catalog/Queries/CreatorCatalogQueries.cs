using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog.Queries;

/// <summary>
/// The caller's own releases with their tracks, newest first, offset-paginated (the creator's catalog editor).
/// Only the caller's own profile is read, so there is nothing to guard beyond the policy; a caller without a
/// profile gets an empty page.
/// </summary>
public record GetMyReleasesQuery(int Page = 1, int PageSize = 20) : IRequest<CreatorReleasePageResponse>;

public class GetMyReleasesHandler(IAppDbContext db, ICurrentUser currentUser, IR2Service r2)
    : IRequestHandler<GetMyReleasesQuery, CreatorReleasePageResponse>
{
    public async Task<CreatorReleasePageResponse> Handle(GetMyReleasesQuery query, CancellationToken ct)
    {
        Guid? artistId = await db.Artists.AsNoTracking()
            .Where(a => a.UserId == currentUser.UserId)
            .Select(a => (Guid?)a.Id)
            .FirstOrDefaultAsync(ct);
        if (artistId is null) return new CreatorReleasePageResponse([], 0, query.Page, query.PageSize);

        IQueryable<Release> mine = db.Releases.AsNoTracking().Where(r => r.ArtistId == artistId);
        int total = await mine.CountAsync(ct);
        List<Release> page = await mine
            .Include(r => r.Tracks)
            .OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(ct);

        // D19 DL2: which releases on this page can't be deleted right now. SF5 (D29): one batched check for the page
        // (three queries) instead of up to four queries per release. Admins aren't refused, so they never see a block.
        IReadOnlySet<Guid> blocked = OwnershipGuard.IsAdmin(currentUser)
            ? new HashSet<Guid>()
            : await CatalogDeleteRules.BlockedReleaseIdsAsync(db, page.ToDictionary(
                r => r.Id,
                r => (IReadOnlyCollection<Guid>)r.Tracks.Where(t => t.DeletedAt == null).Select(t => t.Id).ToList()), ct);

        List<CreatorReleaseWithTracksResponse> items = page.Select(r => new CreatorReleaseWithTracksResponse(
            CreatorCatalogMapping.Map(r, r2) with { DeleteBlockedReason = blocked.Contains(r.Id) ? CatalogDeleteMessages.ReleaseBlocked : null },
            r.Tracks.Where(t => t.DeletedAt == null).OrderBy(t => t.CreatedAt).Select(CreatorCatalogMapping.Map).ToList()))
            .ToList();
        return new CreatorReleasePageResponse(items, total, query.Page, query.PageSize);
    }
}

public class GetMyReleasesValidator : AbstractValidator<GetMyReleasesQuery>
{
    public GetMyReleasesValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

/// <summary>One track for its owner or an admin (non-public read through the guard: 404 for anyone else).</summary>
public record GetCreatorTrackQuery(Guid TrackId) : IRequest<CreatorTrackResponse>;

public class GetCreatorTrackHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetCreatorTrackQuery, CreatorTrackResponse>
{
    public async Task<CreatorTrackResponse> Handle(GetCreatorTrackQuery query, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, query.TrackId, currentUser, ct);
        // D19 DL2: the page replaces its Delete button with this reason. Admins aren't refused, so they never see one.
        string? deleteBlocked = OwnershipGuard.IsAdmin(currentUser) ? null : await CatalogDeleteRules.TrackBlockedReasonAsync(db, track.Id, ct);
        return CreatorCatalogMapping.Map(track) with { DeleteBlockedReason = deleteBlocked };
    }
}

public class GetCreatorTrackValidator : AbstractValidator<GetCreatorTrackQuery>
{
    public GetCreatorTrackValidator() => RuleFor(x => x.TrackId).NotEmpty();
}
