using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Commands;

/// <summary>
/// The caller deletes their own account (risk-areas P1.7; instructions §7.4: account deletion keeps the work).
///
/// - Re-confirms the password first. An account with no password (OAuth sign-in only) can't confirm one; the "fresh
///   OAuth sign-in" alternative needs an auth-time claim, which is Auth code and out of this run's scope (gap, in the
///   run report).
/// - **Deleted:** the Identity user and the account's private rows: saved images (the "likes" that exist today),
///   onboarding state, Help search history, in-app notifications addressed to the account. Traffic events are
///   unlinked from the account and kept for aggregates. (Follows, playlists and notification preferences don't exist
///   yet.)
/// - **Kept, with the person's name dropped:** rows that record what someone else did or that others rely on: conduct
///   reports they filed (reporter name cleared), reviews they wrote (author shown as "Deleted account"), support
///   threads, and the audit log. They keep their ids (L1/F1 decide retention).
/// - **The creator profile stays:** <c>Artist.DetachFromAccount</c> sets <c>UserId</c> to null and records
///   <c>AccountDeletedAt</c>; its tracks, releases, status, suspension and soft delete are untouched, so the published
///   work stays exactly as visible as it was, attributed to the same profile. Only an admin can edit a detached profile.
///
/// The row changes are tracked first and the Identity user is deleted second: Identity's store shares this request's
/// context, so its save commits both together, and a failure deletes nothing.
/// </summary>
public record DeleteMyAccountCommand(DeleteMyAccountRequest Request) : IRequest, IAuditableCommand
{
    // Filled by the handler, read by AuditLogBehavior after it succeeds.
    public Guid DeletedUserId { get; set; }

    public string AuditAction => "account.deleted";
    public string AuditTargetType => "User";
    public Guid AuditTargetId => DeletedUserId;
}

public class DeleteMyAccountHandler(IAppDbContext db, ICurrentUser currentUser, IIdentityService identity, TimeProvider clock)
    : IRequestHandler<DeleteMyAccountCommand>
{
    public const string WrongPasswordMessage = "That password isn't right, so your account was not deleted.";

    public async Task Handle(DeleteMyAccountCommand command, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        command.DeletedUserId = userId;

        string? email = await identity.GetUserEmailAsync(userId, ct);
        if (email is null) throw new NotFoundException("User", userId);
        (bool passwordOk, _, _) = await identity.LoginAsync(email, command.Request.Password);
        if (!passwordOk) throw new BusinessRuleViolationException(WrongPasswordMessage);

        DateTime now = clock.GetUtcNow().UtcDateTime;

        db.SavedPortfolioImages.RemoveRange(await db.SavedPortfolioImages.Where(s => s.UserId == userId).ToListAsync(ct));
        db.UserOnboardingStates.RemoveRange(await db.UserOnboardingStates.Where(o => o.UserId == userId).ToListAsync(ct));
        // IgnoreQueryFilters: soft-deleted rows hold the same personal data and go too (approved usage, architecture.md).
        db.HelpSearchLogs.RemoveRange(
            await db.HelpSearchLogs.IgnoreQueryFilters().Where(h => h.UserId == userId).ToListAsync(ct));
        db.NotificationLogs.RemoveRange(
            await db.NotificationLogs.IgnoreQueryFilters().Where(n => n.RecipientId == userId).ToListAsync(ct));

        foreach (TrafficEvent traffic in await db.TrafficEvents.Where(t => t.UserId == userId).ToListAsync(ct))
            traffic.DetachUser();
        foreach (ConductReport report in await db.ConductReports.Where(r => r.ReporterUserId == userId).ToListAsync(ct))
            report.AnonymiseReporter();
        foreach (Review review in await db.Reviews.Where(r => r.AuthorUserId == userId).ToListAsync(ct))
            review.AnonymiseAuthor();

        // IgnoreQueryFilters: a soft-deleted profile is detached too, so no row keeps pointing at the deleted account.
        Artist? artist = await db.Artists.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.UserId == userId, ct);
        artist?.DetachFromAccount(now);

        await identity.DeleteUserAsync(userId, ct);
        await db.SaveChangesAsync(ct);
    }
}

public class DeleteMyAccountValidator : AbstractValidator<DeleteMyAccountCommand>
{
    public DeleteMyAccountValidator() => RuleFor(x => x.Request.Password).NotEmpty().MaximumLength(200);
}
