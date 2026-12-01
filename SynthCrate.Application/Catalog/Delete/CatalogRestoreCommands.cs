using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Catalog.Delete;

// Admin "Recently deleted" and restore (D19 P3, DL7). Every read here sees soft-deleted rows on purpose
// (IgnoreQueryFilters), behind the AdminOnly policy on the routes: approved usages in architecture.md.

// ── List ─────────────────────────────────────────────────────────────────────

/// <summary>
/// Tracks and releases deleted within the restore window, newest first. A track deleted together with its release
/// (same instant) is listed under the release, not on its own, because restoring the release brings it back.
/// </summary>
public record GetDeletedCatalogQuery(int Page = 1, int PageSize = 25) : IRequest<DeletedCatalogPageResponse>;

public class GetDeletedCatalogHandler(IAppDbContext db, IOptions<CatalogDeleteOptions> options, TimeProvider clock)
    : IRequestHandler<GetDeletedCatalogQuery, DeletedCatalogPageResponse>
{
    public async Task<DeletedCatalogPageResponse> Handle(GetDeletedCatalogQuery query, CancellationToken ct)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        int days = options.Value.RestoreDays;
        DateTime since = now.AddDays(-days);

        var releases = await db.Releases.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.DeletedAt != null && r.DeletedAt >= since)
            .Select(r => new
            {
                r.Id,
                r.Title,
                r.DeletedAt,
                r.Artist.FirstName,
                r.Artist.LastName,
                TrackCount = db.Tracks.IgnoreQueryFilters().Count(t => t.ReleaseId == r.Id && t.DeletedAt == r.DeletedAt),
                Purged = db.Tracks.IgnoreQueryFilters().Any(t => t.ReleaseId == r.Id && t.DeletedAt == r.DeletedAt && t.StoragePurgedAt != null),
            })
            .ToListAsync(ct);
        var tracks = await db.Tracks.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.DeletedAt != null && t.DeletedAt >= since && !(t.Release.DeletedAt != null && t.Release.DeletedAt == t.DeletedAt))
            .Select(t => new { t.Id, t.Title, t.DeletedAt, t.Artist.FirstName, t.Artist.LastName, Purged = t.StoragePurgedAt != null })
            .ToListAsync(ct);

        // Bounded by the window (at most RestoreDays of deletions), so the two lists are merged and paged in memory.
        List<DeletedCatalogItemResponse> all = releases
            .Select(r => Item(r.Id, "Release", r.Title, r.FirstName, r.LastName, r.DeletedAt!.Value, r.Purged, r.TrackCount))
            .Concat(tracks.Select(t => Item(t.Id, "Track", t.Title, t.FirstName, t.LastName, t.DeletedAt!.Value, t.Purged, 1)))
            .OrderByDescending(i => i.DeletedAt).ThenBy(i => i.Id)
            .ToList();
        List<DeletedCatalogItemResponse> page = all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return new DeletedCatalogPageResponse(page, all.Count, query.Page, query.PageSize, days);

        DeletedCatalogItemResponse Item(Guid id, string type, string title, string first, string last, DateTime deletedAt, bool purged, int trackCount) =>
            new(id, type, title, $"{first} {last}".Trim(), deletedAt,
                Math.Max(0, (int)Math.Ceiling((deletedAt.AddDays(days) - now).TotalDays)), purged, trackCount);
    }
}

public class GetDeletedCatalogValidator : AbstractValidator<GetDeletedCatalogQuery>
{
    public GetDeletedCatalogValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

// ── Restore a track ──────────────────────────────────────────────────────────

public record RestoreDeletedTrackCommand(Guid TrackId) : IRequest<Unit>, IAuditableCommand
{
    public const string ReleaseDeletedMessage = "This track's release was deleted too. Restore the release instead.";

    public string AuditAction => CatalogDeleteAudit.TrackRestored;
    public string AuditTargetType => nameof(ModerationTargetType.Track);
    public Guid AuditTargetId => TrackId;

    /// <summary>Set by the handler for the audit row (DL8).</summary>
    public string? RestoredStatus { get; set; }
}

public class RestoreDeletedTrackHandler(IAppDbContext db, TimeProvider clock, CatalogChangeEffects effects)
    : IRequestHandler<RestoreDeletedTrackCommand, Unit>
{
    public async Task<Unit> Handle(RestoreDeletedTrackCommand command, CancellationToken ct)
    {
        Track track = await db.Tracks.IgnoreQueryFilters().Include(t => t.Release)
            .FirstOrDefaultAsync(t => t.Id == command.TrackId && t.DeletedAt != null, ct)
            ?? throw new NotFoundException(nameof(Track), command.TrackId);
        if (track.StoragePurged) throw new ConflictException(CatalogDeleteMessages.AudioPurged);
        if (track.Release.DeletedAt is not null) throw new ConflictException(RestoreDeletedTrackCommand.ReleaseDeletedMessage);

        track.RestoreDeleted(clock.GetUtcNow().UtcDateTime);
        command.RestoredStatus = track.Status.ToString();
        await db.SaveChangesAsync(ct);
        // Collected after saving: the track is visible to the query again.
        await effects.PropagateAsync(ModerationTargetType.Track, track.Id, ct);
        return Unit.Value;
    }
}

public class RestoreDeletedTrackValidator : AbstractValidator<RestoreDeletedTrackCommand>
{
    public RestoreDeletedTrackValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Restore a release ────────────────────────────────────────────────────────

public record RestoreDeletedReleaseCommand(Guid ReleaseId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => CatalogDeleteAudit.ReleaseRestored;
    public string AuditTargetType => nameof(ModerationTargetType.Release);
    public Guid AuditTargetId => ReleaseId;

    /// <summary>Set by the handler for the audit row (DL8).</summary>
    public string? RestoredStatus { get; set; }
    public int TrackCount { get; set; }
}

public class RestoreDeletedReleaseHandler(IAppDbContext db, TimeProvider clock, CatalogChangeEffects effects)
    : IRequestHandler<RestoreDeletedReleaseCommand, Unit>
{
    public async Task<Unit> Handle(RestoreDeletedReleaseCommand command, CancellationToken ct)
    {
        Release release = await db.Releases.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == command.ReleaseId && r.DeletedAt != null, ct)
            ?? throw new NotFoundException(nameof(Release), command.ReleaseId);
        // Only the tracks deleted with the release (same instant), not ones deleted earlier on their own.
        List<Track> tracks = await db.Tracks.IgnoreQueryFilters()
            .Where(t => t.ReleaseId == release.Id && t.DeletedAt == release.DeletedAt)
            .ToListAsync(ct);
        if (tracks.Any(t => t.StoragePurged)) throw new ConflictException(CatalogDeleteMessages.AudioPurged);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        release.RestoreDeleted(now);
        foreach (Track track in tracks) track.RestoreDeleted(now);
        command.RestoredStatus = release.Status.ToString();
        command.TrackCount = tracks.Count;
        await db.SaveChangesAsync(ct);
        await effects.PropagateAsync(ModerationTargetType.Release, release.Id, ct);
        return Unit.Value;
    }
}

public class RestoreDeletedReleaseValidator : AbstractValidator<RestoreDeletedReleaseCommand>
{
    public RestoreDeletedReleaseValidator() => RuleFor(x => x.ReleaseId).NotEmpty();
}
