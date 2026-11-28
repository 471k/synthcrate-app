using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Moderation;

/// <summary>A loaded moderation target and the creator who owns it.</summary>
public sealed record LoadedTarget(ModerationTargetType Type, Guid Id, string Title, string Status, Artist Creator, Track? Track, Release? Release)
{
    public string? PublicPath => Type switch
    {
        ModerationTargetType.Track => $"/track/{Track!.Slug}",
        ModerationTargetType.CreatorProfile => Creator.Slug is null ? null : $"/artist/{Creator.Slug}",
        _ => null,
    };

    public ModerationTargetResponse ToResponse() =>
        new(Type.ToString(), Id, Title, Status, Creator.Id, $"{Creator.FirstName} {Creator.LastName}".Trim(), PublicPath);
}

/// <summary>
/// Targets of reports and decisions (risk-areas P5.2): tracks, releases and creator profiles (comments and playlists
/// do not exist yet). A decision calls the target's own state method, so a restore returns exactly what it was
/// (P1.2). Which actions fit which target:
/// - Track, Release: Dismiss, Warn, Hide, TakeDown;
/// - CreatorProfile: Dismiss, Warn, Suspend.
/// </summary>
public static class ModerationTargets
{
    private const string SuspendedStatus = "Suspended";

    public static readonly ModerationTargetType[] Reportable =
        [ModerationTargetType.Track, ModerationTargetType.Release, ModerationTargetType.CreatorProfile];

    public static bool Fits(ModerationTargetType target, ModerationAction action) => target switch
    {
        ModerationTargetType.Track or ModerationTargetType.Release => action is not ModerationAction.Suspend,
        ModerationTargetType.CreatorProfile => action is ModerationAction.Dismiss or ModerationAction.Warn or ModerationAction.Suspend,
        _ => false,
    };

    public static async Task<LoadedTarget?> LoadAsync(IAppDbContext db, ModerationTargetType type, Guid id, CancellationToken ct)
    {
        switch (type)
        {
            case ModerationTargetType.Track:
                Track? track = await db.Tracks.Include(t => t.Artist).Include(t => t.Release).FirstOrDefaultAsync(t => t.Id == id, ct);
                return track is null ? null : new LoadedTarget(type, id, track.Title, track.Status.ToString(), track.Artist, track, track.Release);
            case ModerationTargetType.Release:
                Release? release = await db.Releases.Include(r => r.Artist).FirstOrDefaultAsync(r => r.Id == id, ct);
                return release is null ? null : new LoadedTarget(type, id, release.Title, release.Status.ToString(), release.Artist, null, release);
            case ModerationTargetType.CreatorProfile:
                Artist? artist = await db.Artists.FirstOrDefaultAsync(a => a.Id == id, ct);
                return artist is null
                    ? null
                    : new LoadedTarget(type, id, $"{artist.FirstName} {artist.LastName}".Trim(), artist.IsSuspended ? SuspendedStatus : "Active", artist, null, null);
            default:
                return null;
        }
    }

    public static async Task<LoadedTarget> LoadRequiredAsync(IAppDbContext db, ModerationTargetType type, Guid id, CancellationToken ct) =>
        await LoadAsync(db, type, id, ct) ?? throw new NotFoundException(type.ToString(), id);

    /// <summary>Whether the public can see the target now (the single visibility rule, P1.3).</summary>
    public static async Task<bool> IsPubliclyVisibleAsync(IAppDbContext db, ModerationTargetType type, Guid id, CancellationToken ct) => type switch
    {
        ModerationTargetType.Track => await db.Tracks.AsNoTracking().WherePubliclyVisible().AnyAsync(t => t.Id == id, ct),
        ModerationTargetType.Release => await db.Releases.AsNoTracking().WherePubliclyVisible().AnyAsync(r => r.Id == id, ct),
        ModerationTargetType.CreatorProfile => await db.Artists.AsNoTracking().WherePubliclyVisible().AnyAsync(a => a.Id == id, ct),
        _ => false,
    };

    /// <summary>Applies the decision's action to its target and returns the status it replaced.</summary>
    public static string Apply(LoadedTarget target, ModerationDecision decision, DateTime now)
    {
        string previous = target.Status;
        string reason = $"Moderation decision {decision.Id} ({decision.GroundCode})";
        switch (decision.Action)
        {
            case ModerationAction.Hide when target.Track is not null && target.Type == ModerationTargetType.Track:
                target.Track.Hide(reason, now);
                break;
            case ModerationAction.Hide when target.Release is not null:
                target.Release.Hide(reason, now);
                break;
            case ModerationAction.TakeDown when target.Track is not null && target.Type == ModerationTargetType.Track:
                target.Track.TakeDown(decision.Id, now);
                break;
            case ModerationAction.TakeDown when target.Release is not null:
                target.Release.TakeDown(decision.Id, now);
                break;
            case ModerationAction.Suspend:
                target.Creator.Suspend(reason, now);
                break;
            case ModerationAction.Dismiss:
            case ModerationAction.Warn:
                break;
            default:
                throw new BusinessRuleViolationException($"{decision.Action} does not apply to a {target.Type}.");
        }
        return previous;
    }

    /// <summary>
    /// An upheld appeal: the target returns to exactly what it was before the decision (P5.2), using the status each
    /// decision froze (<see cref="ModerationDecision.PreviousStatus"/>), so stacked decisions unwind correctly.
    /// - This decision is the latest one still in force on the target: the target goes back to the status it remembers
    ///   (kept current when an older decision is reversed first; else the decision's frozen one), remembering what the
    ///   next older decision in force had replaced.
    /// - A later decision is still in force: the target stays as it is, but reversing that later decision will now
    ///   return it to the status this decision had replaced.
    /// Call it before the appeal's own row is saved as upheld (the reversed decision must still count as in force).
    /// </summary>
    public static async Task RestoreAsync(IAppDbContext db, LoadedTarget target, ModerationDecision decision, DateTime now, CancellationToken ct)
    {
        if (decision.Action == ModerationAction.Suspend)
        {
            if (!await AnotherSuspensionHoldsAsync(db, decision, ct)) target.Creator.Unsuspend(now);
            return;
        }
        if (decision.Action is not (ModerationAction.Hide or ModerationAction.TakeDown)) return;

        List<ModerationDecision> inForce = await VisibilityDecisionsInForceAsync(db, decision, ct);
        // A takedown names the decision behind it, which also orders two decisions made in the same instant.
        Guid? takenDownBy = target.Type == ModerationTargetType.Track
            ? (target.Track!.Status == TrackStatus.TakenDown ? target.Track.TakenDownByDecisionId : null)
            : (target.Release!.Status == ReleaseStatus.TakenDown ? target.Release.TakenDownByDecisionId : null);
        bool laterInForce = inForce.Any(d => d.DecidedAt > decision.DecidedAt || d.Id == takenDownBy);
        ModerationDecision? olderInForce = inForce
            .Where(d => d.DecidedAt <= decision.DecidedAt && d.Id != takenDownBy)
            .MaxBy(d => d.DecidedAt);

        if (target.Type == ModerationTargetType.Track)
        {
            TrackStatus frozen = Enum.Parse<TrackStatus>(decision.PreviousStatus!);
            if (laterInForce) target.Track!.ReplaceRememberedStatus(frozen, now);
            else target.Track!.RestoreTo(target.Track.PreviousStatus ?? frozen, ParseOrNull<TrackStatus>(olderInForce?.PreviousStatus), now);
        }
        else
        {
            ReleaseStatus frozen = Enum.Parse<ReleaseStatus>(decision.PreviousStatus!);
            if (laterInForce) target.Release!.ReplaceRememberedStatus(frozen, now);
            else target.Release!.RestoreTo(target.Release.PreviousStatus ?? frozen, ParseOrNull<ReleaseStatus>(olderInForce?.PreviousStatus), now);
        }
    }

    /// <summary>
    /// Whether another suspension keeps the creator suspended once this one is reversed: a later suspension still in
    /// force (it stands on its own), or, when this decision found the creator already suspended, an earlier one still in
    /// force. An earlier one that was reversed, or a suspension an admin lifted before this decision (it froze
    /// "Active"), does not hold.
    /// </summary>
    private static async Task<bool> AnotherSuspensionHoldsAsync(IAppDbContext db, ModerationDecision decision, CancellationToken ct)
    {
        List<Guid> reversed = await db.ModerationAppeals.Where(a => a.Status == AppealStatus.Upheld).Select(a => a.DecisionId).ToListAsync(ct);
        var inForce = await db.ModerationDecisions.AsNoTracking()
            .Where(d => d.Id != decision.Id && d.TargetType == decision.TargetType && d.TargetId == decision.TargetId
                     && d.Action == ModerationAction.Suspend && !reversed.Contains(d.Id))
            .Select(d => new { d.DecidedAt, d.PreviousStatus })
            .ToListAsync(ct);
        bool wasAlreadySuspended = decision.PreviousStatus == SuspendedStatus;
        // Two decisions in the same instant: the one that found the creator already suspended came second.
        bool IsLater(DateTime at, string? previous) =>
            at > decision.DecidedAt || (at == decision.DecidedAt && previous == SuspendedStatus && !wasAlreadySuspended);
        return inForce.Any(d => IsLater(d.DecidedAt, d.PreviousStatus))
            || (wasAlreadySuspended && inForce.Any(d => !IsLater(d.DecidedAt, d.PreviousStatus)));
    }

    /// <summary>Hide and takedown decisions on the same target, other than this one, not reversed by an upheld appeal.</summary>
    private static async Task<List<ModerationDecision>> VisibilityDecisionsInForceAsync(IAppDbContext db, ModerationDecision decision, CancellationToken ct)
    {
        List<Guid> reversed = await db.ModerationAppeals.Where(a => a.Status == AppealStatus.Upheld).Select(a => a.DecisionId).ToListAsync(ct);
        return await db.ModerationDecisions.AsNoTracking()
            .Where(d => d.Id != decision.Id && d.TargetType == decision.TargetType && d.TargetId == decision.TargetId
                     && (d.Action == ModerationAction.Hide || d.Action == ModerationAction.TakeDown)
                     && !reversed.Contains(d.Id))
            .ToListAsync(ct);
    }

    private static T? ParseOrNull<T>(string? value) where T : struct, Enum =>
        value is not null && Enum.TryParse(value, out T parsed) ? parsed : null;

    /// <summary>The tracks whose public visibility a decision on this target changes.</summary>
    public static async Task<List<(Guid Id, string Slug)>> AffectedTracksAsync(IAppDbContext db, ModerationTargetType type, Guid id, CancellationToken ct)
    {
        IQueryable<Track> tracks = type switch
        {
            ModerationTargetType.Track => db.Tracks.Where(t => t.Id == id),
            ModerationTargetType.Release => db.Tracks.Where(t => t.ReleaseId == id),
            ModerationTargetType.CreatorProfile => db.Tracks.Where(t => t.ArtistId == id),
            _ => db.Tracks.Where(_ => false),
        };
        var rows = await tracks.AsNoTracking().Select(t => new { t.Id, t.Slug }).ToListAsync(ct);
        return rows.Select(r => (r.Id, r.Slug)).ToList();
    }
}
