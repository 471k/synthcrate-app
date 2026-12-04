using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.AiDetection;

/// <summary>Whether scans can run here: the detector has credentials and the storage can presign originals.</summary>
public interface IAiDetectionReadiness
{
    bool IsConfigured { get; }
}

/// <summary>Shared reads for the AI detection read models.</summary>
public static class AiScanReads
{
    public static Task<TrackAiScan?> LatestCompletedAsync(IAppDbContext db, Guid trackId, CancellationToken ct) =>
        db.TrackAiScans.AsNoTracking()
            .Where(s => s.TrackId == trackId && s.Status == AiScanStatus.Completed)
            .OrderByDescending(s => s.CompletedAt)
            .FirstOrDefaultAsync(ct);

    /// <summary>PD67: whether the track has an open "scored human-made" flag, only resolved ones, or none (one query).</summary>
    public static async Task<HumanScanReview> HumanScanReviewAsync(IAppDbContext db, Guid trackId, CancellationToken ct)
    {
        List<ModerationFlagStatus> statuses = await db.ModerationFlags.AsNoTracking()
            .Where(f => f.TargetType == ModerationTargetType.Track && f.TargetId == trackId && f.Type == ModerationFlagType.AiScanScoresHuman)
            .Select(f => f.Status).Distinct().ToListAsync(ct);
        return statuses.Contains(ModerationFlagStatus.Open) ? HumanScanReview.Open
            : statuses.Contains(ModerationFlagStatus.Resolved) ? HumanScanReview.Resolved
            : HumanScanReview.None;
    }

    public static Task<bool> ReviewOpenAsync(IAppDbContext db, Guid trackId, CancellationToken ct) =>
        db.ModerationFlags.AsNoTracking().AnyAsync(f => f.TargetType == ModerationTargetType.Track && f.TargetId == trackId
            && f.Type == ModerationFlagType.AiScanReviewRequested && f.Status == ModerationFlagStatus.Open, ct);

    public static AdminAiScanResponse ToAdmin(TrackAiScan s, Track t) =>
        ToAdmin(s, t.Title, t.Slug, PublicTrackMapping.CreatorName(t.Artist), t.AiScoreHiddenReason);

    public static AdminAiScanResponse ToAdmin(TrackAiScan s, string title, string slug, string creatorName, string? hiddenReason) => new(
        s.Id, s.TrackId, title, slug, creatorName, s.Trigger.ToString(), s.Status.ToString(),
        s.Priority, s.Attempts, s.RequestedAt, s.StartedAt, s.CompletedAt, s.NextAttemptAt, s.Vendor, s.VendorModelVersion,
        s.AudioSource, s.DurationSeconds, s.AnalyzedDurationSeconds, s.ProbabilityAi, s.Confidence, s.Prediction?.ToString(),
        s.MostLikelyGenerator, s.VocalsAiProbability, s.InstrumentalAiProbability, s.WindowCount, s.AiWindowCount,
        s.AiInvolvementPercent, s.MeanWindowAiScore, s.ChunkThresholdUsed, s.FailureCode,
        hiddenReason is not null, hiddenReason);
}

// ── Creator: the scan view of an owned track ───────────────────────────────────

/// <summary>The creator's view of their track's detection (AI detection P3.2). Ownership guard: 404 for others.</summary>
public record GetCreatorAiDetectionQuery(Guid TrackId) : IRequest<CreatorAiDetectionResponse>;

public class GetCreatorAiDetectionHandler(IAppDbContext db, ICurrentUser user, IOptions<AiDetectionOptions> options)
    : IRequestHandler<GetCreatorAiDetectionQuery, CreatorAiDetectionResponse>
{
    public async Task<CreatorAiDetectionResponse> Handle(GetCreatorAiDetectionQuery q, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, q.TrackId, user, ct);
        AiDetectionOptions o = options.Value;
        TrackAiScan? completed = await AiScanReads.LatestCompletedAsync(db, track.Id, ct);
        TrackAiScan? latest = await db.TrackAiScans.AsNoTracking().Where(s => s.TrackId == track.Id)
            .OrderByDescending(s => s.RequestedAt).FirstOrDefaultAsync(ct);
        TrackProvenance? provenance = await db.TrackProvenances.AsNoTracking().Include(p => p.Generator)
            .FirstOrDefaultAsync(p => p.TrackId == track.Id && p.GeneratorId != Guid.Empty, ct);

        // The creator sees the result even when an admin hid it from the public page.
        PublicAiDetectionResponse shown = AiDetectionText.ToPublic(completed, hiddenReason: null, o);
        // PD70: and what listeners see instead, through the same PD67 rule as the public read.
        HumanScanReview review = await AiScanReads.HumanScanReviewAsync(db, track.Id, ct);
        string listenerState = AiDetectionText.ForListener(completed, track.AiScoreHiddenReason, review, o).State;
        return new CreatorAiDetectionResponse(
            shown,
            track.AiScoreHiddenReason is not null,
            latest?.Status.ToString(),
            latest?.FailureCode,
            completed?.ProbabilityAi,
            completed?.Confidence,
            provenance is null ? null : ProvenanceText.GeneratorLabel(provenance, provenance.Generator?.Name ?? string.Empty),
            provenance?.VocalsMode.ToString(),
            await AiScanReads.ReviewOpenAsync(db, track.Id, ct),
            completed is not null,
            completed?.CompletedAt?.AddDays(o.RescanIntervalDays),
            listenerState);
    }
}

public class GetCreatorAiDetectionValidator : AbstractValidator<GetCreatorAiDetectionQuery>
{
    public GetCreatorAiDetectionValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Admin: status, scans, rescan, score visibility ─────────────────────────────

/// <summary>The admin status card (AI detection P3.2).</summary>
public record GetAiDetectionStatusQuery : IRequest<AiDetectionStatusResponse>;

public class GetAiDetectionStatusHandler(
    IAppDbContext db, IAiDetectionQuota quota, IAiDetectionReadiness readiness, IAiMusicDetector detector,
    IOptions<AiDetectionOptions> options, TimeProvider clock)
    : IRequestHandler<GetAiDetectionStatusQuery, AiDetectionStatusResponse>
{
    public async Task<AiDetectionStatusResponse> Handle(GetAiDetectionStatusQuery q, CancellationToken ct)
    {
        AiDetectionOptions o = options.Value;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        AiDetectionQuotaSnapshot usage = await quota.GetSnapshotAsync(now, ct);
        int pending = await db.TrackAiScans.CountAsync(s => s.Status == AiScanStatus.Pending, ct);
        int failed = await db.TrackAiScans.CountAsync(s => s.Status == AiScanStatus.Failed && s.CompletedAt >= now.AddDays(-7), ct);
        int inScope = await db.Tracks.CountAsync(t => (t.Status == TrackStatus.Published || t.Status == TrackStatus.Processed)
            && t.OriginalObjectKey != null, ct);
        int uploadsLastWeek = await db.TrackAiScans.CountAsync(s => s.Trigger == AiScanTrigger.Upload && s.RequestedAt >= now.AddDays(-7), ct);
        (bool fits, int? days) = AiDetectionText.Backlog(inScope, o.RescanIntervalDays, uploadsLastWeek / 7.0, o.Limits.PerDay, o.Limits.PerMonth);

        return new AiDetectionStatusResponse(o.Enabled, readiness.IsConfigured, o.VendorTermsReviewed, detector.Vendor,
            usage.UsedToday, o.Limits.PerDay, usage.UsedThisMonth, o.Limits.PerMonth, usage.VendorRemainingDaily,
            usage.VendorRemainingMonthly, usage.PausedUntil, pending, failed, inScope, o.RescanIntervalDays, fits, days);
    }
}

public class GetAiDetectionStatusValidator : AbstractValidator<GetAiDetectionStatusQuery>;

/// <summary>The scans table (AI detection P3.2): newest first, 50 a page, filterable by status and track.</summary>
public record ListAiScansQuery(string? Status, Guid? TrackId, int Page) : IRequest<AdminAiScanPageResponse>;

public class ListAiScansHandler(IAppDbContext db) : IRequestHandler<ListAiScansQuery, AdminAiScanPageResponse>
{
    public const int PageSize = 50;

    public async Task<AdminAiScanPageResponse> Handle(ListAiScansQuery q, CancellationToken ct)
    {
        IQueryable<TrackAiScan> scans = db.TrackAiScans.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Status) && Enum.TryParse(q.Status, ignoreCase: true, out AiScanStatus status))
            scans = scans.Where(s => s.Status == status);
        if (q.TrackId is Guid trackId) scans = scans.Where(s => s.TrackId == trackId);
        // Anonymous rows (hence var): EF translates ordering and paging over them, not over a constructor projection.
        var rows = scans.Join(db.Tracks.AsNoTracking(), s => s.TrackId, t => t.Id, (s, t) => new
        {
            Scan = s,
            t.Title,
            t.Slug,
            t.Artist.FirstName,
            t.Artist.LastName,
            t.AiScoreHiddenReason,
        });

        int total = await rows.CountAsync(ct);
        int page = Math.Max(1, q.Page);
        var items = await rows.OrderByDescending(r => r.Scan.RequestedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .ToListAsync(ct);
        return new AdminAiScanPageResponse(
            items.Select(r => AiScanReads.ToAdmin(r.Scan, r.Title, r.Slug, $"{r.FirstName} {r.LastName}".Trim(), r.AiScoreHiddenReason)).ToList(),
            total, page, PageSize);
    }
}

public class ListAiScansValidator : AbstractValidator<ListAiScansQuery>
{
    public ListAiScansValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Status).Must(s => s is null || Enum.TryParse(s, ignoreCase: true, out AiScanStatus _))
            .WithMessage("Unknown scan status.");
    }
}

/// <summary>One scan with its stored vendor response (AI detection P3.2).</summary>
public record GetAiScanQuery(Guid ScanId) : IRequest<AdminAiScanDetailResponse>;

public class GetAiScanHandler(IAppDbContext db) : IRequestHandler<GetAiScanQuery, AdminAiScanDetailResponse>
{
    public async Task<AdminAiScanDetailResponse> Handle(GetAiScanQuery q, CancellationToken ct)
    {
        TrackAiScan scan = await db.TrackAiScans.AsNoTracking().FirstOrDefaultAsync(s => s.Id == q.ScanId, ct)
            ?? throw new NotFoundException(nameof(TrackAiScan), q.ScanId);
        Track track = await db.Tracks.AsNoTracking().Include(t => t.Artist).FirstOrDefaultAsync(t => t.Id == scan.TrackId, ct)
            ?? throw new NotFoundException(nameof(TrackAiScan), q.ScanId);
        return new AdminAiScanDetailResponse(AiScanReads.ToAdmin(scan, track), scan.VendorResponseJson);
    }
}

public class GetAiScanValidator : AbstractValidator<GetAiScanQuery>
{
    public GetAiScanValidator() => RuleFor(x => x.ScanId).NotEmpty();
}

/// <summary>An admin queues a new scan for a track (AI detection P3.2). Audited; returns the open scan if one exists.</summary>
public record AdminRescanTrackCommand(Guid TrackId) : IRequest<AdminAiScanResponse>, IAuditableCommand
{
    public string AuditAction => "AiDetection.RescanRequested";
    public string AuditTargetType => nameof(Track);
    public Guid AuditTargetId => TrackId;
}

public class AdminRescanTrackHandler(IAppDbContext db, IAiScanRequester requester, TimeProvider clock)
    : IRequestHandler<AdminRescanTrackCommand, AdminAiScanResponse>
{
    public async Task<AdminAiScanResponse> Handle(AdminRescanTrackCommand c, CancellationToken ct)
    {
        Track track = await db.Tracks.Include(t => t.Artist).FirstOrDefaultAsync(t => t.Id == c.TrackId, ct)
            ?? throw new NotFoundException(nameof(Track), c.TrackId);
        TrackAiScan scan = await requester.RequestAsync(track.Id, AiScanTrigger.AdminRequest, clock.GetUtcNow().UtcDateTime, ct);
        await db.SaveChangesAsync(ct);
        return AiScanReads.ToAdmin(scan, track);
    }
}

public class AdminRescanTrackValidator : AbstractValidator<AdminRescanTrackCommand>
{
    public AdminRescanTrackValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

/// <summary>
/// An admin hides or shows a track's public AI score (AI detection P3.2). Audited and reversible; a reason (≤ 300) is
/// required to hide. The creator and admins still see the result while it is hidden.
/// </summary>
public record SetAiScoreVisibilityCommand(Guid TrackId, bool Hidden, string? Reason) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => Hidden ? "AiDetection.ScoreHidden" : "AiDetection.ScoreShown";
    public string AuditTargetType => nameof(Track);
    public Guid AuditTargetId => TrackId;
}

public class SetAiScoreVisibilityHandler(IAppDbContext db, TimeProvider clock) : IRequestHandler<SetAiScoreVisibilityCommand, Unit>
{
    public async Task<Unit> Handle(SetAiScoreVisibilityCommand c, CancellationToken ct)
    {
        Track track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == c.TrackId, ct) ?? throw new NotFoundException(nameof(Track), c.TrackId);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        if (c.Hidden) track.HideAiScore(c.Reason!, now);
        else track.ShowAiScore(now);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class SetAiScoreVisibilityValidator : AbstractValidator<SetAiScoreVisibilityCommand>
{
    public SetAiScoreVisibilityValidator()
    {
        RuleFor(x => x.TrackId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Give a reason for hiding the AI score.").MaximumLength(300).When(x => x.Hidden);
        RuleFor(x => x.Reason).MaximumLength(300);
    }
}

// ── Creator: ask for a review of a scan (P4) ───────────────────────────────────

/// <summary>
/// A creator asks an admin to review their track's AI scan (AI detection P4). Ownership guard (404 for others) and the
/// suspension rule (403). 409 while a review is open; 422 before the first completed scan. Raises an
/// <c>AiScanReviewRequested</c> flag (no free text from the creator) and queues a <c>CreatorReviewRequest</c> rescan.
/// Audited. The public page keeps the current score until the new scan completes.
/// </summary>
public record RequestAiReviewCommand(Guid TrackId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "AiDetection.ReviewRequested";
    public string AuditTargetType => nameof(Track);
    public Guid AuditTargetId => TrackId;
}

public class RequestAiReviewHandler(IAppDbContext db, ICurrentUser user, IAiScanRequester requester, TimeProvider clock)
    : IRequestHandler<RequestAiReviewCommand, Unit>
{
    public const string AlreadyOpenMessage = "A review is already open for this track.";
    public const string NotScannedMessage = "This track hasn't been scanned yet.";

    public async Task<Unit> Handle(RequestAiReviewCommand c, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, c.TrackId, user, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, user);
        if (await AiScanReads.ReviewOpenAsync(db, track.Id, ct)) throw new ConflictException(AlreadyOpenMessage);
        TrackAiScan scan = await AiScanReads.LatestCompletedAsync(db, track.Id, ct)
            ?? throw new BusinessRuleViolationException(NotScannedMessage);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        db.ModerationFlags.Add(new ModerationFlag(ModerationFlagType.AiScanReviewRequested, ModerationTargetType.Track, track.Id,
            $"Creator asked for a review of AI scan {scan.Id}.", now));
        await requester.RequestAsync(track.Id, AiScanTrigger.CreatorReviewRequest, now, ct);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class RequestAiReviewValidator : AbstractValidator<RequestAiReviewCommand>
{
    public RequestAiReviewValidator() => RuleFor(x => x.TrackId).NotEmpty();
}
