using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Catalog.Delete;

// The delete flow (PD31, D19). A delete is a soft delete in one confirmed action (DL1): the row gets DeletedAt, leaves
// every public surface at once through the global filter and CatalogVisibility, and keeps its slug and every history
// row (plays, aggregates, chart entries, staff picks, AI scans, provenance, moderation and audit rows: DL4). The audio
// stays in storage for the restore window and is purged after it (DL3, DeletedCatalogPurgeJob). Creators can't delete
// while moderation is open or after a takedown (DL2); admins can.

/// <summary>Audit names (DL8).</summary>
public static class CatalogDeleteAudit
{
    public const string TrackDeleted = "catalog.track.deleted";
    public const string ReleaseDeleted = "catalog.release.deleted";
    public const string TrackRestored = "catalog.track.restored";
    public const string ReleaseRestored = "catalog.release.restored";
}

/// <summary>What creators and visitors are told (DL2, DL5, DL7).</summary>
public static class CatalogDeleteMessages
{
    public const string TrackBlocked = "This track is under review or was removed by moderation, so it can't be deleted right now.";
    public const string ReleaseBlocked = "This release or one of its tracks is under review or was removed by moderation, so it can't be deleted right now.";
    public const string TrackGone = "This track was deleted by its creator.";
    public const string ReleaseGone = "This release was deleted by its creator.";
    public const string AudioPurged = "The audio for this track was already removed, so it can't be restored.";
}

/// <summary>
/// DL2: a creator's delete is refused while the track (or, for a release, the release or any of its tracks) is taken
/// down, has an open or triaged content report, or has an unresolved moderation flag. Keeps the evidence and stops a
/// creator deleting to dodge a report.
/// </summary>
public static class CatalogDeleteRules
{
    public static async Task<bool> IsUnderModerationAsync(IAppDbContext db, Guid? releaseId, IReadOnlyCollection<Guid> trackIds, CancellationToken ct)
    {
        bool takenDown = await db.Tracks.AnyAsync(t => trackIds.Contains(t.Id) && t.Status == TrackStatus.TakenDown, ct)
            || (releaseId is Guid rid && await db.Releases.AnyAsync(r => r.Id == rid && r.Status == ReleaseStatus.TakenDown, ct));
        if (takenDown) return true;

        bool openReport = await db.ContentReports.AnyAsync(r =>
            (r.Status == ContentReportStatus.Open || r.Status == ContentReportStatus.Triaged)
            && ((r.TargetType == ModerationTargetType.Track && trackIds.Contains(r.TargetId))
                || (releaseId != null && r.TargetType == ModerationTargetType.Release && r.TargetId == releaseId)), ct);
        if (openReport) return true;

        return await db.ModerationFlags.AnyAsync(f =>
            f.Status == ModerationFlagStatus.Open
            && ((f.TargetType == ModerationTargetType.Track && trackIds.Contains(f.TargetId))
                || (releaseId != null && f.TargetType == ModerationTargetType.Release && f.TargetId == releaseId)), ct);
    }

    /// <summary>
    /// SF5 (D29): the same rule as <see cref="IsUnderModerationAsync"/> for a whole page of releases in three queries
    /// (taken down, open or triaged reports, open flags) instead of up to four per release. Each key is a release id;
    /// its value is the ids of that release's live tracks. Returns the releases that can't be deleted right now.
    /// </summary>
    public static async Task<IReadOnlySet<Guid>> BlockedReleaseIdsAsync(
        IAppDbContext db, IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> trackIdsByRelease, CancellationToken ct)
    {
        HashSet<Guid> blocked = [];
        if (trackIdsByRelease.Count == 0) return blocked;
        List<Guid> releaseIds = trackIdsByRelease.Keys.ToList();
        List<Guid> trackIds = trackIdsByRelease.Values.SelectMany(ids => ids).Distinct().ToList();

        List<ModerationHit> hits = [];
        List<Guid> takenDownIds = await db.Tracks
            .Where(t => trackIds.Contains(t.Id) && t.Status == TrackStatus.TakenDown)
            .Select(t => t.Id)
            .Concat(db.Releases.Where(r => releaseIds.Contains(r.Id) && r.Status == ReleaseStatus.TakenDown).Select(r => r.Id))
            .ToListAsync(ct);
        // Track and release ids share one column here; the lookup below types each id by where it was asked for
        // (release key or track value), so a hit counts only for the release that holds it.
        HashSet<Guid> takenDown = [.. takenDownIds];

        hits.AddRange(await db.ContentReports
            .Where(r => (r.Status == ContentReportStatus.Open || r.Status == ContentReportStatus.Triaged)
                && ((r.TargetType == ModerationTargetType.Track && trackIds.Contains(r.TargetId))
                    || (r.TargetType == ModerationTargetType.Release && releaseIds.Contains(r.TargetId))))
            .Select(r => new ModerationHit(r.TargetType, r.TargetId))
            .ToListAsync(ct));
        hits.AddRange(await db.ModerationFlags
            .Where(f => f.Status == ModerationFlagStatus.Open
                && ((f.TargetType == ModerationTargetType.Track && trackIds.Contains(f.TargetId))
                    || (f.TargetType == ModerationTargetType.Release && releaseIds.Contains(f.TargetId))))
            .Select(f => new ModerationHit(f.TargetType, f.TargetId))
            .ToListAsync(ct));

        HashSet<Guid> flaggedTracks = [.. hits.Where(h => h.Type == ModerationTargetType.Track).Select(h => h.Id)];
        HashSet<Guid> flaggedReleases = [.. hits.Where(h => h.Type == ModerationTargetType.Release).Select(h => h.Id)];
        foreach ((Guid releaseId, IReadOnlyCollection<Guid> tracks) in trackIdsByRelease)
        {
            if (takenDown.Contains(releaseId) || flaggedReleases.Contains(releaseId)
                || tracks.Any(id => takenDown.Contains(id) || flaggedTracks.Contains(id)))
                blocked.Add(releaseId);
        }
        return blocked;
    }

    private sealed record ModerationHit(ModerationTargetType Type, Guid Id);

    /// <summary>The reason the owner's Delete button is replaced by a note (null when they may delete).</summary>
    public static async Task<string?> TrackBlockedReasonAsync(IAppDbContext db, Guid trackId, CancellationToken ct) =>
        await IsUnderModerationAsync(db, null, [trackId], ct) ? CatalogDeleteMessages.TrackBlocked : null;
}

// ── Delete a track ───────────────────────────────────────────────────────────

public record DeleteTrackCommand(Guid TrackId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => CatalogDeleteAudit.TrackDeleted;
    public string AuditTargetType => nameof(ModerationTargetType.Track);
    public Guid AuditTargetId => TrackId;

    /// <summary>Set by the handler for the audit row (DL8).</summary>
    public string? PreviousStatus { get; set; }
}

public class DeleteTrackHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, CatalogChangeEffects effects)
    : IRequestHandler<DeleteTrackCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTrackCommand command, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.TrackId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        if (!OwnershipGuard.IsAdmin(currentUser) && await CatalogDeleteRules.IsUnderModerationAsync(db, null, [track.Id], ct))
            throw new ConflictException(CatalogDeleteMessages.TrackBlocked);

        // Collected before saving: afterwards the soft-delete filter hides the track from the query.
        AffectedCatalogPages pages = await effects.CollectAsync(ModerationTargetType.Track, track.Id, ct);
        command.PreviousStatus = track.Status.ToString();
        track.Delete(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        await effects.ApplyAsync(pages, CatalogChangeEffects.SitemapTypesFor(ModerationTargetType.Track), ct);
        return Unit.Value;
    }
}

public class DeleteTrackValidator : AbstractValidator<DeleteTrackCommand>
{
    public DeleteTrackValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Delete a release (and all its tracks) ────────────────────────────────────

public record DeleteReleaseCommand(Guid ReleaseId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => CatalogDeleteAudit.ReleaseDeleted;
    public string AuditTargetType => nameof(ModerationTargetType.Release);
    public Guid AuditTargetId => ReleaseId;

    /// <summary>Set by the handler for the audit row (DL8).</summary>
    public string? PreviousStatus { get; set; }
    public int TrackCount { get; set; }
}

public class DeleteReleaseHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, CatalogChangeEffects effects)
    : IRequestHandler<DeleteReleaseCommand, Unit>
{
    public async Task<Unit> Handle(DeleteReleaseCommand command, CancellationToken ct)
    {
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, command.ReleaseId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        List<Track> tracks = await db.Tracks.Where(t => t.ReleaseId == release.Id).ToListAsync(ct);
        List<Guid> trackIds = tracks.Select(t => t.Id).ToList();
        if (!OwnershipGuard.IsAdmin(currentUser) && await CatalogDeleteRules.IsUnderModerationAsync(db, release.Id, trackIds, ct))
            throw new ConflictException(CatalogDeleteMessages.ReleaseBlocked);

        AffectedCatalogPages pages = await effects.CollectAsync(ModerationTargetType.Release, release.Id, ct);
        command.PreviousStatus = release.Status.ToString();
        command.TrackCount = tracks.Count;
        // One instant for the release and its tracks: a restore brings back exactly these (DL7).
        DateTime now = clock.GetUtcNow().UtcDateTime;
        release.Delete(now);
        foreach (Track track in tracks) track.Delete(now);
        await db.SaveChangesAsync(ct);
        await effects.ApplyAsync(pages, CatalogChangeEffects.SitemapTypesFor(ModerationTargetType.Release), ct);
        return Unit.Value;
    }
}

public class DeleteReleaseValidator : AbstractValidator<DeleteReleaseCommand>
{
    public DeleteReleaseValidator() => RuleFor(x => x.ReleaseId).NotEmpty();
}
