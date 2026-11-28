using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Moderation;

// ── Filing a report (anonymous) ──────────────────────────────────────────────

/// <summary>
/// Report content (risk-areas P5.3). Anonymous or signed in. A filled honeypot (<c>Website</c>) is accepted and
/// discarded. The target must be publicly visible (else 404). Writes one row and does nothing else: no state change,
/// no notification. The client address is kept only as the truncated, peppered hash used for plays.
/// </summary>
public record FileContentReportCommand(FileContentReportRequest Request) : IRequest<Unit>;

public class FileContentReportHandler(IAppDbContext db, IPlayClientContext clientContext, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<FileContentReportCommand, Unit>
{
    public async Task<Unit> Handle(FileContentReportCommand command, CancellationToken ct)
    {
        FileContentReportRequest r = command.Request;
        if (!string.IsNullOrEmpty(r.Website)) return Unit.Value;

        ModerationTargetType targetType = Enum.Parse<ModerationTargetType>(r.TargetType, ignoreCase: true);
        ReportReason reason = Enum.Parse<ReportReason>(r.Reason, ignoreCase: true);
        if (!await ModerationTargets.IsPubliclyVisibleAsync(db, targetType, r.TargetId, ct))
            throw new NotFoundException(targetType.ToString(), r.TargetId);

        PlayClient? client = clientContext.Describe();
        db.ContentReports.Add(ContentReport.File(
            targetType, r.TargetId, reason, currentUser.IsAuthenticated ? currentUser.UserId : null, r.ReporterName, r.ReporterEmail,
            r.GoodFaithConfirmed, r.ExplanationText, r.ClaimedWorkUrl, r.ImpersonatedPartyName,
            client?.IpPrefixHash ?? string.Empty, client?.DeviceHash ?? string.Empty, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class FileContentReportValidator : AbstractValidator<FileContentReportCommand>
{
    public const string ContactRequiredMessage = "Rights claims and impersonation reports need your name, your email and the good-faith statement.";

    public FileContentReportValidator()
    {
        RuleFor(x => x.Request.TargetType)
            .Must(t => Enum.TryParse(t, true, out ModerationTargetType v) && ModerationTargets.Reportable.Contains(v))
            .WithMessage("Choose what you are reporting: a track, a release or a creator.");
        RuleFor(x => x.Request.TargetId).NotEmpty();
        RuleFor(x => x.Request.Reason)
            .Must(r => Enum.TryParse(r, true, out ReportReason v) && Enum.IsDefined(v))
            .WithMessage("Choose a reason.");
        RuleFor(x => x.Request.ExplanationText).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Request.ReporterName).MaximumLength(200);
        RuleFor(x => x.Request.ReporterEmail).MaximumLength(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Request.ReporterEmail));
        RuleFor(x => x.Request.ClaimedWorkUrl).MaximumLength(2000)
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            .When(x => !string.IsNullOrWhiteSpace(x.Request.ClaimedWorkUrl))
            .WithMessage("Enter the full web address of your work, starting with https://.");
        RuleFor(x => x.Request.ImpersonatedPartyName).MaximumLength(200);
        RuleFor(x => x.Request.Website).MaximumLength(200);
        RuleFor(x => x.Request)
            .Must(r => !string.IsNullOrWhiteSpace(r.ReporterName) && !string.IsNullOrWhiteSpace(r.ReporterEmail) && r.GoodFaithConfirmed)
            .When(x => Enum.TryParse(x.Request.Reason, true, out ReportReason v) && ContentReport.NeedsContactDetails(v))
            .WithName("Request")
            .WithMessage(ContactRequiredMessage);
    }
}

// ── Admin: queue work ────────────────────────────────────────────────────────

public record AssignReportCommand(Guid ReportId, AssignReportRequest Request) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "moderation.report_assigned";
    public string AuditTargetType => nameof(ContentReport);
    public Guid AuditTargetId => ReportId;
}

public class AssignReportHandler(IAppDbContext db, ICurrentUser currentUser) : IRequestHandler<AssignReportCommand, Unit>
{
    public async Task<Unit> Handle(AssignReportCommand command, CancellationToken ct)
    {
        ContentReport report = await db.ContentReports.FirstOrDefaultAsync(r => r.Id == command.ReportId, ct)
            ?? throw new NotFoundException(nameof(ContentReport), command.ReportId);
        report.Assign(command.Request.Unassign ? null : command.Request.AdminId ?? currentUser.UserId);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class AssignReportValidator : AbstractValidator<AssignReportCommand>
{
    public AssignReportValidator() => RuleFor(x => x.ReportId).NotEmpty();
}

public record AddModerationNoteCommand(Guid ReportId, string Text) : IRequest<ModerationNoteResponse>, IAuditableCommand
{
    public string AuditAction => "moderation.note_added";
    public string AuditTargetType => nameof(ContentReport);
    public Guid AuditTargetId => ReportId;
}

public class AddModerationNoteHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<AddModerationNoteCommand, ModerationNoteResponse>
{
    public async Task<ModerationNoteResponse> Handle(AddModerationNoteCommand command, CancellationToken ct)
    {
        if (!await db.ContentReports.AnyAsync(r => r.Id == command.ReportId, ct))
            throw new NotFoundException(nameof(ContentReport), command.ReportId);
        ModerationNote note = new(command.ReportId, currentUser.UserId, command.Text, clock.GetUtcNow().UtcDateTime);
        db.ModerationNotes.Add(note);
        await db.SaveChangesAsync(ct);
        return new ModerationNoteResponse(note.Id, note.AdminId, note.Text, note.CreatedAt);
    }
}

public class AddModerationNoteValidator : AbstractValidator<AddModerationNoteCommand>
{
    public AddModerationNoteValidator()
    {
        RuleFor(x => x.ReportId).NotEmpty();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(2000);
    }
}

// ── Admin: decisions ─────────────────────────────────────────────────────────

/// <summary>
/// A moderation decision (risk-areas P5.2–P5.4), on a report or admin-initiated (no report). It applies the action
/// through the target's state method, freezes the statement of reasons, closes the report, propagates a visibility
/// change (caches, charts), tells the creator and the reporter, and feeds the strike and reporter-abuse signals.
/// Audited with ids and the action vocabulary only.
/// </summary>
public record DecideCommand(Guid? ReportId, ModerationDecisionRequest Request) : IRequest<ModerationDecisionResponse>, IAuditableCommand
{
    private readonly Guid _id = Guid.NewGuid();
    public Guid NewId => _id;
    public string AuditAction => "moderation.decision_issued";
    public string AuditTargetType => nameof(ModerationDecision);
    public Guid AuditTargetId => _id;
}

public class DecideHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IOptions<ModerationOptions> options,
    TimeProvider clock,
    ModerationPropagation propagation,
    ModerationNotifier notifier,
    ModerationSignals signals) : IRequestHandler<DecideCommand, ModerationDecisionResponse>
{
    public const string AlreadyDecidedMessage = "This report has already been decided.";

    public async Task<ModerationDecisionResponse> Handle(DecideCommand command, CancellationToken ct)
    {
        ModerationDecisionRequest r = command.Request;
        ContentReport? report = null;
        ModerationTargetType targetType;
        Guid targetId;
        if (command.ReportId is Guid reportId)
        {
            report = await db.ContentReports.FirstOrDefaultAsync(x => x.Id == reportId, ct) ?? throw new NotFoundException(nameof(ContentReport), reportId);
            if (report.IsClosed) throw new ConflictException(AlreadyDecidedMessage);
            (targetType, targetId) = (report.TargetType, report.TargetId);
        }
        else
        {
            targetType = Enum.Parse<ModerationTargetType>(r.TargetType!, ignoreCase: true);
            targetId = r.TargetId!.Value;
        }

        ModerationAction action = Enum.Parse<ModerationAction>(r.Action, ignoreCase: true);
        ModerationGroundCode ground = Enum.Parse<ModerationGroundCode>(r.GroundCode, ignoreCase: true);
        if (!ModerationTargets.Fits(targetType, action))
            throw new BusinessRuleViolationException($"{action} does not apply to a {targetType}.");

        LoadedTarget target = await ModerationTargets.LoadRequiredAsync(db, targetType, targetId, ct);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        int window = options.Value.AppealWindowDays;
        ModerationDecision decision = new(report?.Id, targetType, targetId, target.Creator.Id, action, ground, r.FactsAndCircumstances,
            r.CountsAsStrike, r.TerritorialScope ?? ModerationDecision.GlobalScope, ModerationWording.RedressInfo(window), target.Status,
            currentUser.UserId, now)
        { Id = command.NewId };
        ModerationTargets.Apply(target, decision, now);
        StatementOfReasonsResponse statement = StatementOfReasons.Build(decision, target, window);
        decision.FreezeStatement(StatementOfReasons.Serialize(statement));
        db.ModerationDecisions.Add(decision);
        report?.Close(action, now);
        await db.SaveChangesAsync(ct);

        if (decision.ChangesVisibility) await propagation.PropagateAsync(targetType, targetId, ct);
        await notifier.DecisionIssuedAsync(decision, target.Creator, statement, ct);
        if (report is not null) await notifier.ReportResolvedAsync(report, decision, ct);
        if (decision.CountsAsStrike) await signals.AfterStrikeAsync(target.Creator.Id, ct);
        if (report is not null && action == ModerationAction.Dismiss) await signals.AfterDismissalAsync(report, ct);
        await db.SaveChangesAsync(ct);

        return StatementOfReasons.ToResponse(decision);
    }
}

public class DecideValidator : AbstractValidator<DecideCommand>
{
    public DecideValidator()
    {
        RuleFor(x => x.Request.Action).Must(a => Enum.TryParse(a, true, out ModerationAction v) && Enum.IsDefined(v)).WithMessage("Choose an action.");
        RuleFor(x => x.Request.GroundCode).Must(g => Enum.TryParse(g, true, out ModerationGroundCode v) && Enum.IsDefined(v)).WithMessage("Choose a ground.");
        RuleFor(x => x.Request.FactsAndCircumstances).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.Request.TerritorialScope).MaximumLength(100);
        When(x => x.ReportId is null, () =>
        {
            RuleFor(x => x.Request.TargetType)
                .Must(t => Enum.TryParse(t, true, out ModerationTargetType v) && ModerationTargets.Reportable.Contains(v))
                .WithMessage("Name the target: a track, a release or a creator.");
            RuleFor(x => x.Request.TargetId).NotNull().NotEqual(Guid.Empty);
        });
    }
}

/// <summary>Admin: lift a suspension. Audited; propagated so the creator's catalog is public again at once.</summary>
public record UnsuspendCreatorCommand(Guid ArtistId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "moderation.creator_unsuspended";
    public string AuditTargetType => nameof(Artist);
    public Guid AuditTargetId => ArtistId;
}

public class UnsuspendCreatorHandler(IAppDbContext db, TimeProvider clock, ModerationPropagation propagation) : IRequestHandler<UnsuspendCreatorCommand, Unit>
{
    public async Task<Unit> Handle(UnsuspendCreatorCommand command, CancellationToken ct)
    {
        Artist artist = await db.Artists.FirstOrDefaultAsync(a => a.Id == command.ArtistId, ct) ?? throw new NotFoundException(nameof(Artist), command.ArtistId);
        if (!artist.IsSuspended) return Unit.Value;
        artist.Unsuspend(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        await propagation.PropagateAsync(ModerationTargetType.CreatorProfile, artist.Id, ct);
        return Unit.Value;
    }
}

public class UnsuspendCreatorValidator : AbstractValidator<UnsuspendCreatorCommand>
{
    public UnsuspendCreatorValidator() => RuleFor(x => x.ArtistId).NotEmpty();
}

// ── Admin: appeals ───────────────────────────────────────────────────────────

/// <summary>
/// Admin: decide an appeal. Upheld restores the target to exactly what it was (P1.2: <c>Restore()</c>, or lifting a
/// suspension) and propagates; rejected changes nothing. The creator is told either way.
/// </summary>
public record DecideAppealCommand(Guid AppealId, DecideAppealRequest Request) : IRequest<ModerationAppealResponse>, IAuditableCommand
{
    public string AuditAction => "moderation.appeal_decided";
    public string AuditTargetType => nameof(ModerationAppeal);
    public Guid AuditTargetId => AppealId;
}

public class DecideAppealHandler(
    IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, ModerationPropagation propagation, ModerationNotifier notifier)
    : IRequestHandler<DecideAppealCommand, ModerationAppealResponse>
{
    public async Task<ModerationAppealResponse> Handle(DecideAppealCommand command, CancellationToken ct)
    {
        ModerationAppeal appeal = await db.ModerationAppeals.FirstOrDefaultAsync(a => a.Id == command.AppealId, ct)
            ?? throw new NotFoundException(nameof(ModerationAppeal), command.AppealId);
        ModerationDecision decision = await db.ModerationDecisions.FirstAsync(d => d.Id == appeal.DecisionId, ct);
        LoadedTarget target = await ModerationTargets.LoadRequiredAsync(db, decision.TargetType, decision.TargetId, ct);
        DateTime now = clock.GetUtcNow().UtcDateTime;

        if (command.Request.Upheld) await ModerationTargets.RestoreAsync(db, target, decision, now, ct);
        appeal.Decide(command.Request.Upheld, currentUser.UserId, command.Request.OutcomeNote, now);
        await db.SaveChangesAsync(ct);

        if (command.Request.Upheld && decision.ChangesVisibility) await propagation.PropagateAsync(decision.TargetType, decision.TargetId, ct);
        await notifier.AppealDecidedAsync(appeal, target.Creator, StatementOfReasons.Read(decision), ct);
        await db.SaveChangesAsync(ct);
        return ModerationMapping.Appeal(appeal, decision);
    }
}

public class DecideAppealValidator : AbstractValidator<DecideAppealCommand>
{
    public DecideAppealValidator()
    {
        RuleFor(x => x.AppealId).NotEmpty();
        RuleFor(x => x.Request.OutcomeNote).MaximumLength(2000);
    }
}

// ── Admin: flags and protected names ─────────────────────────────────────────

public record ResolveFlagCommand(Guid FlagId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "moderation.flag_resolved";
    public string AuditTargetType => nameof(ModerationFlag);
    public Guid AuditTargetId => FlagId;
}

public class ResolveFlagHandler(IAppDbContext db) : IRequestHandler<ResolveFlagCommand, Unit>
{
    public async Task<Unit> Handle(ResolveFlagCommand command, CancellationToken ct)
    {
        ModerationFlag flag = await db.ModerationFlags.FirstOrDefaultAsync(f => f.Id == command.FlagId, ct)
            ?? throw new NotFoundException(nameof(ModerationFlag), command.FlagId);
        flag.Resolve();
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class ResolveFlagValidator : AbstractValidator<ResolveFlagCommand>
{
    public ResolveFlagValidator() => RuleFor(x => x.FlagId).NotEmpty();
}

/// <summary>Admin: protect a name. Every existing creator whose name matches gets a flag at once. Audited.</summary>
public record AddProtectedNameCommand(string DisplayName) : IRequest<ProtectedNameResponse>, IAuditableCommand
{
    private readonly Guid _id = Guid.NewGuid();
    public Guid NewId => _id;
    public string AuditAction => "moderation.protected_name_added";
    public string AuditTargetType => nameof(ProtectedName);
    public Guid AuditTargetId => _id;
}

public class AddProtectedNameHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<AddProtectedNameCommand, ProtectedNameResponse>
{
    public const string DuplicateMessage = "That name, or one that normalises the same way, is already protected.";

    public async Task<ProtectedNameResponse> Handle(AddProtectedNameCommand command, CancellationToken ct)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        ProtectedName name = new(command.DisplayName, currentUser.UserId, now) { Id = command.NewId };
        if (await db.ProtectedNames.AnyAsync(p => p.NormalizedName == name.NormalizedName, ct)) throw new ConflictException(DuplicateMessage);
        db.ProtectedNames.Add(name);

        var creators = await db.Artists.AsNoTracking().Select(a => new { a.Id, a.FirstName, a.LastName }).ToListAsync(ct);
        foreach (var c in creators.Where(c => NameNormalizer.Normalize($"{c.FirstName} {c.LastName}") == name.NormalizedName))
            await ProtectedNameScreen.FlagAsync(db, c.Id, name.DisplayName, now, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DuplicateKeyViolation.IsOn(ex, "ix_protected_names_normalized_name"))
        {
            throw new ConflictException(DuplicateMessage);
        }
        return new ProtectedNameResponse(name.Id, name.DisplayName, name.NormalizedName, name.AddedAt);
    }
}

public class AddProtectedNameValidator : AbstractValidator<AddProtectedNameCommand>
{
    public AddProtectedNameValidator() => RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200);
}

public record RemoveProtectedNameCommand(Guid Id) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "moderation.protected_name_removed";
    public string AuditTargetType => nameof(ProtectedName);
    public Guid AuditTargetId => Id;
}

public class RemoveProtectedNameHandler(IAppDbContext db) : IRequestHandler<RemoveProtectedNameCommand, Unit>
{
    public async Task<Unit> Handle(RemoveProtectedNameCommand command, CancellationToken ct)
    {
        ProtectedName name = await db.ProtectedNames.FirstOrDefaultAsync(p => p.Id == command.Id, ct)
            ?? throw new NotFoundException(nameof(ProtectedName), command.Id);
        db.ProtectedNames.Remove(name);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class RemoveProtectedNameValidator : AbstractValidator<RemoveProtectedNameCommand>
{
    public RemoveProtectedNameValidator() => RuleFor(x => x.Id).NotEmpty();
}

// ── Creator: appeals ─────────────────────────────────────────────────────────

/// <summary>
/// A creator appeals a decision on their own content (risk-areas P5.3): one appeal per decision, within
/// <c>Moderation:AppealWindowDays</c>. Another creator's decision is 404. A suspended creator can still appeal.
/// </summary>
public record SubmitAppealCommand(Guid DecisionId, string AppealText) : IRequest<ModerationNoticeResponse>, IAuditableCommand
{
    public string AuditAction => "moderation.appeal_submitted";
    public string AuditTargetType => nameof(ModerationDecision);
    public Guid AuditTargetId => DecisionId;
}

public class SubmitAppealHandler(IAppDbContext db, ICurrentUser currentUser, IOptions<ModerationOptions> options, TimeProvider clock)
    : IRequestHandler<SubmitAppealCommand, ModerationNoticeResponse>
{
    public const string AlreadyAppealedMessage = "You have already appealed this decision.";
    public const string NotAppealableMessage = "A dismissed report changed nothing, so there is nothing to appeal.";
    public const string WindowClosedMessage = "The appeal window for this decision has closed.";

    public async Task<ModerationNoticeResponse> Handle(SubmitAppealCommand command, CancellationToken ct)
    {
        ModerationDecision decision = await ModerationMapping.LoadOwnDecisionAsync(db, currentUser, command.DecisionId, ct);
        if (!decision.IsAppealable) throw new BusinessRuleViolationException(NotAppealableMessage);
        if (await db.ModerationAppeals.AnyAsync(a => a.DecisionId == decision.Id, ct)) throw new ConflictException(AlreadyAppealedMessage);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        int window = options.Value.AppealWindowDays;
        if (now > decision.DecidedAt.AddDays(window)) throw new BusinessRuleViolationException(WindowClosedMessage);

        ModerationAppeal appeal = new(decision.Id, command.AppealText, currentUser.UserId, now);
        db.ModerationAppeals.Add(appeal);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DuplicateKeyViolation.IsOn(ex, "ix_moderation_appeals_decision_id"))
        {
            throw new ConflictException(AlreadyAppealedMessage);
        }
        return ModerationMapping.Notice(decision, appeal, window, now);
    }
}

public class SubmitAppealValidator : AbstractValidator<SubmitAppealCommand>
{
    public SubmitAppealValidator()
    {
        RuleFor(x => x.DecisionId).NotEmpty();
        RuleFor(x => x.AppealText).NotEmpty().MaximumLength(2000);
    }
}
