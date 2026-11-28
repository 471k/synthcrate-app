using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Moderation;

public static class ModerationMapping
{
    public static ModerationAppealResponse Appeal(ModerationAppeal a, ModerationDecision d) =>
        new(a.Id, a.DecisionId, a.AppealText, a.AppealedByUserId, a.AppealedAt, a.Status.ToString(), a.DecidedAt, a.OutcomeNote,
            StatementOfReasons.ToResponse(d));

    public static ModerationNoticeResponse Notice(ModerationDecision d, ModerationAppeal? appeal, int appealWindowDays, DateTime now)
    {
        DateTime deadline = d.DecidedAt.AddDays(appealWindowDays);
        bool canAppeal = d.IsAppealable && appeal is null && now <= deadline;
        return new ModerationNoticeResponse(d.Id, d.Action.ToString(), d.DecidedAt, StatementOfReasons.Read(d), canAppeal,
            d.IsAppealable ? deadline : null, appeal?.Status.ToString(), appeal?.OutcomeNote);
    }

    /// <summary>
    /// A decision on the caller's own content (the creator who owned the target at decision time), or 404. An admin
    /// passes, as with every ownership guard.
    /// </summary>
    public static async Task<ModerationDecision> LoadOwnDecisionAsync(IAppDbContext db, ICurrentUser user, Guid decisionId, CancellationToken ct)
    {
        ModerationDecision? decision = await db.ModerationDecisions.FirstOrDefaultAsync(d => d.Id == decisionId, ct);
        if (decision is null) throw new NotFoundException(nameof(ModerationDecision), decisionId);
        if (string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)) return decision;
        Guid? myArtistId = await MyArtistIdAsync(db, user, ct);
        if (myArtistId is null || decision.CreatorArtistId != myArtistId) throw new NotFoundException(nameof(ModerationDecision), decisionId);
        return decision;
    }

    /// <summary>The caller's creator profile, including a suspended one (they must still see notices and appeal).</summary>
    public static async Task<Guid?> MyArtistIdAsync(IAppDbContext db, ICurrentUser user, CancellationToken ct) =>
        await db.Artists.AsNoTracking().Where(a => a.UserId == user.UserId).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);

    public static async Task<Dictionary<Guid, string>> TitlesAsync(IAppDbContext db, IEnumerable<(ModerationTargetType Type, Guid Id)> targets, CancellationToken ct)
    {
        List<(ModerationTargetType Type, Guid Id)> list = targets.ToList();
        List<Guid> trackIds = list.Where(t => t.Type == ModerationTargetType.Track).Select(t => t.Id).ToList();
        List<Guid> releaseIds = list.Where(t => t.Type == ModerationTargetType.Release).Select(t => t.Id).ToList();
        List<Guid> artistIds = list.Where(t => t.Type == ModerationTargetType.CreatorProfile).Select(t => t.Id).ToList();
        Dictionary<Guid, string> titles = [];
        foreach (var t in await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id)).Select(t => new { t.Id, t.Title }).ToListAsync(ct))
            titles[t.Id] = t.Title;
        foreach (var r in await db.Releases.AsNoTracking().Where(r => releaseIds.Contains(r.Id)).Select(r => new { r.Id, r.Title }).ToListAsync(ct))
            titles[r.Id] = r.Title;
        foreach (var a in await db.Artists.AsNoTracking().Where(a => artistIds.Contains(a.Id)).Select(a => new { a.Id, a.FirstName, a.LastName }).ToListAsync(ct))
            titles[a.Id] = $"{a.FirstName} {a.LastName}".Trim();
        return titles;
    }
}

// ── Admin: the queue ─────────────────────────────────────────────────────────

/// <summary>
/// Admin: the report queue, offset-paged, open first by priority then age. Filters: status, reason, target type,
/// assignee ("me", "unassigned" or an admin id).
/// </summary>
public record GetReportsQuery(string? Status, string? Reason, string? TargetType, string? Assignee, int Page = 1, int PageSize = 25)
    : IRequest<ContentReportPageResponse>;

public class GetReportsHandler(IAppDbContext db, ICurrentUser currentUser) : IRequestHandler<GetReportsQuery, ContentReportPageResponse>
{
    public async Task<ContentReportPageResponse> Handle(GetReportsQuery q, CancellationToken ct)
    {
        IQueryable<ContentReport> reports = db.ContentReports.AsNoTracking();
        if (Enum.TryParse(q.Status, true, out ContentReportStatus status)) reports = reports.Where(r => r.Status == status);
        if (Enum.TryParse(q.Reason, true, out ReportReason reason)) reports = reports.Where(r => r.Reason == reason);
        if (Enum.TryParse(q.TargetType, true, out ModerationTargetType targetType)) reports = reports.Where(r => r.TargetType == targetType);
        if (string.Equals(q.Assignee, "me", StringComparison.OrdinalIgnoreCase))
            reports = reports.Where(r => r.AssignedAdminId == currentUser.UserId);
        else if (string.Equals(q.Assignee, "unassigned", StringComparison.OrdinalIgnoreCase))
            reports = reports.Where(r => r.AssignedAdminId == null);
        else if (Guid.TryParse(q.Assignee, out Guid adminId))
            reports = reports.Where(r => r.AssignedAdminId == adminId);

        int total = await reports.CountAsync(ct);
        List<ContentReport> page = await reports
            .OrderBy(r => r.Status == ContentReportStatus.Actioned || r.Status == ContentReportStatus.Dismissed)
            .ThenByDescending(r => r.Priority == ReportPriority.High)
            .ThenBy(r => r.CreatedAt)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .ToListAsync(ct);
        Dictionary<Guid, string> titles = await ModerationMapping.TitlesAsync(db, page.Select(r => (r.TargetType, r.TargetId)), ct);
        return new ContentReportPageResponse(
            page.Select(r => new ContentReportSummaryResponse(r.Id, r.TargetType.ToString(), r.TargetId, titles.GetValueOrDefault(r.TargetId),
                r.Reason.ToString(), r.Status.ToString(), r.Priority.ToString(), r.AssignedAdminId, r.ReporterUserId is null, r.CreatedAt)).ToList(),
            total, q.Page, q.PageSize);
    }
}

public class GetReportsValidator : AbstractValidator<GetReportsQuery>
{
    public GetReportsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

/// <summary>Admin: one report with the reporter's contact details, its target, internal notes and decisions.</summary>
public record GetReportQuery(Guid Id) : IRequest<ContentReportDetailResponse>;

public class GetReportHandler(IAppDbContext db) : IRequestHandler<GetReportQuery, ContentReportDetailResponse>
{
    public async Task<ContentReportDetailResponse> Handle(GetReportQuery q, CancellationToken ct)
    {
        ContentReport r = await db.ContentReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == q.Id, ct)
            ?? throw new NotFoundException(nameof(ContentReport), q.Id);
        LoadedTarget? target = await ModerationTargets.LoadAsync(db, r.TargetType, r.TargetId, ct);
        int others = await db.ContentReports.CountAsync(x => x.Id != r.Id && x.TargetType == r.TargetType && x.TargetId == r.TargetId
                                                             && (x.Status == ContentReportStatus.Open || x.Status == ContentReportStatus.Triaged), ct);
        List<ModerationNote> notes = await db.ModerationNotes.AsNoTracking().Where(n => n.ReportId == r.Id).OrderBy(n => n.CreatedAt).ToListAsync(ct);
        List<ModerationDecision> decisions = await db.ModerationDecisions.AsNoTracking().Where(d => d.ReportId == r.Id).OrderBy(d => d.DecidedAt).ToListAsync(ct);
        return new ContentReportDetailResponse(r.Id, r.Reason.ToString(), r.Status.ToString(), r.Priority.ToString(), r.AssignedAdminId,
            r.ReporterUserId, r.ReporterName, r.ReporterEmail, r.GoodFaithConfirmed, r.ExplanationText, r.ClaimedWorkUrl, r.ImpersonatedPartyName,
            r.CreatedAt, r.ReporterNotifiedAt, target?.ToResponse(), others,
            notes.Select(n => new ModerationNoteResponse(n.Id, n.AdminId, n.Text, n.CreatedAt)).ToList(),
            decisions.Select(StatementOfReasons.ToResponse).ToList());
    }
}

public class GetReportValidator : AbstractValidator<GetReportQuery>
{
    public GetReportValidator() => RuleFor(x => x.Id).NotEmpty();
}

public record GetModerationFlagsQuery(string? Status) : IRequest<List<ModerationFlagResponse>>;

public class GetModerationFlagsHandler(IAppDbContext db) : IRequestHandler<GetModerationFlagsQuery, List<ModerationFlagResponse>>
{
    public async Task<List<ModerationFlagResponse>> Handle(GetModerationFlagsQuery q, CancellationToken ct)
    {
        IQueryable<ModerationFlag> flags = db.ModerationFlags.AsNoTracking();
        if (Enum.TryParse(q.Status, true, out ModerationFlagStatus status)) flags = flags.Where(f => f.Status == status);
        List<ModerationFlag> rows = await flags.OrderByDescending(f => f.CreatedAt).Take(200).ToListAsync(ct);
        return rows.Select(f => new ModerationFlagResponse(f.Id, f.Type.ToString(), f.TargetType.ToString(), f.TargetId, f.Detail, f.Status.ToString(), f.CreatedAt)).ToList();
    }
}

public class GetModerationFlagsValidator : AbstractValidator<GetModerationFlagsQuery>;

public record GetAppealsQuery(string? Status) : IRequest<List<ModerationAppealResponse>>;

public class GetAppealsHandler(IAppDbContext db) : IRequestHandler<GetAppealsQuery, List<ModerationAppealResponse>>
{
    public async Task<List<ModerationAppealResponse>> Handle(GetAppealsQuery q, CancellationToken ct)
    {
        IQueryable<ModerationAppeal> appeals = db.ModerationAppeals.AsNoTracking();
        if (Enum.TryParse(q.Status, true, out AppealStatus status)) appeals = appeals.Where(a => a.Status == status);
        List<ModerationAppeal> rows = await appeals.OrderBy(a => a.AppealedAt).Take(200).ToListAsync(ct);
        List<Guid> decisionIds = rows.Select(a => a.DecisionId).ToList();
        Dictionary<Guid, ModerationDecision> decisions = await db.ModerationDecisions.AsNoTracking()
            .Where(d => decisionIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, ct);
        return rows.Select(a => ModerationMapping.Appeal(a, decisions[a.DecisionId])).ToList();
    }
}

public class GetAppealsValidator : AbstractValidator<GetAppealsQuery>;

public record GetProtectedNamesQuery : IRequest<List<ProtectedNameResponse>>;

public class GetProtectedNamesHandler(IAppDbContext db) : IRequestHandler<GetProtectedNamesQuery, List<ProtectedNameResponse>>
{
    public async Task<List<ProtectedNameResponse>> Handle(GetProtectedNamesQuery q, CancellationToken ct)
    {
        List<ProtectedName> rows = await db.ProtectedNames.AsNoTracking().OrderBy(p => p.DisplayName).ToListAsync(ct);
        return rows.Select(p => new ProtectedNameResponse(p.Id, p.DisplayName, p.NormalizedName, p.AddedAt)).ToList();
    }
}

public class GetProtectedNamesValidator : AbstractValidator<GetProtectedNamesQuery>;

/// <summary>Admin: one creator's suspension state, strikes and open flags.</summary>
public record GetCreatorModerationStatusQuery(Guid ArtistId) : IRequest<CreatorModerationStatusResponse>;

public class GetCreatorModerationStatusHandler(IAppDbContext db) : IRequestHandler<GetCreatorModerationStatusQuery, CreatorModerationStatusResponse>
{
    public async Task<CreatorModerationStatusResponse> Handle(GetCreatorModerationStatusQuery q, CancellationToken ct)
    {
        Artist artist = await db.Artists.AsNoTracking().FirstOrDefaultAsync(a => a.Id == q.ArtistId, ct)
            ?? throw new NotFoundException(nameof(Artist), q.ArtistId);
        int strikes = await db.ModerationDecisions.CountAsync(d => d.CreatorArtistId == artist.Id && d.CountsAsStrike, ct);
        int flags = await db.ModerationFlags.CountAsync(f => f.TargetType == ModerationTargetType.CreatorProfile && f.TargetId == artist.Id
                                                             && f.Status == ModerationFlagStatus.Open, ct);
        return new CreatorModerationStatusResponse(artist.Id, artist.IsSuspended, artist.SuspendedAt, strikes, flags);
    }
}

public class GetCreatorModerationStatusValidator : AbstractValidator<GetCreatorModerationStatusQuery>
{
    public GetCreatorModerationStatusValidator() => RuleFor(x => x.ArtistId).NotEmpty();
}

// ── Creator: notices ─────────────────────────────────────────────────────────

/// <summary>
/// A creator's moderation notices (risk-areas P5.3): every non-dismissal decision on content they owned, with the
/// frozen statement of reasons and where their appeal stands. Only their own (by creator profile).
/// </summary>
public record GetMyModerationNoticesQuery : IRequest<List<ModerationNoticeResponse>>;

public class GetMyModerationNoticesHandler(IAppDbContext db, ICurrentUser currentUser, IOptions<ModerationOptions> options, TimeProvider clock)
    : IRequestHandler<GetMyModerationNoticesQuery, List<ModerationNoticeResponse>>
{
    public async Task<List<ModerationNoticeResponse>> Handle(GetMyModerationNoticesQuery q, CancellationToken ct)
    {
        Guid? artistId = await ModerationMapping.MyArtistIdAsync(db, currentUser, ct);
        if (artistId is null) return [];
        List<ModerationDecision> decisions = await db.ModerationDecisions.AsNoTracking()
            .Where(d => d.CreatorArtistId == artistId && d.Action != ModerationAction.Dismiss)
            .OrderByDescending(d => d.DecidedAt).ToListAsync(ct);
        List<Guid> ids = decisions.Select(d => d.Id).ToList();
        Dictionary<Guid, ModerationAppeal> appeals = await db.ModerationAppeals.AsNoTracking()
            .Where(a => ids.Contains(a.DecisionId)).ToDictionaryAsync(a => a.DecisionId, ct);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return decisions.Select(d => ModerationMapping.Notice(d, appeals.GetValueOrDefault(d.Id), options.Value.AppealWindowDays, now)).ToList();
    }
}

public class GetMyModerationNoticesValidator : AbstractValidator<GetMyModerationNoticesQuery>;
