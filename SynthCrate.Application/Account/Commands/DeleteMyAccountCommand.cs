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
/// - Re-confirms it's the account's owner first (D51, AS5). An account with a password: that password, as before
///   (same check, same message); Google or an emailed link is refused for it. An account without a password (Google
///   or Apple sign-up): a fresh Google re-sign-in or the single-use emailed link (<see cref="IAccountProofVerifier"/>).
///   The audit row records which (<c>password</c>, <c>google</c>, <c>email-link</c>), never the proof.
/// - **Deleted:** the Identity user and the account's private rows: sign-in sessions (D68; every device is signed out),
///   onboarding state, Help search history, in-app notifications addressed to the account. Traffic events are unlinked from the account and kept for aggregates.
///   (Follows, playlists and notification preferences don't exist yet; saved images and reviews went with the
///   template portfolio, UX5, 2026-11-28.)
/// - **Kept, with the person's name dropped:** rows that record what someone else did or that others rely on: content
///   reports they filed (reporter name cleared), support threads, and the audit log. They keep their ids (L1/F1 decide
///   retention).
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

    /// <summary>How the deletion was confirmed (AS9): <c>password</c>, <c>google</c> or <c>email-link</c>.</summary>
    public string Method { get; set; } = string.Empty;

    public string AuditAction => "account.deleted";
    public string AuditTargetType => "User";
    public Guid AuditTargetId => DeletedUserId;
}

public class DeleteMyAccountHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccountProofVerifier proofVerifier,
    IUserSessionService sessions,
    TimeProvider clock)
    : IRequestHandler<DeleteMyAccountCommand>
{
    public const string WrongPasswordMessage = "That password isn't right, so your account was not deleted.";

    public async Task Handle(DeleteMyAccountCommand command, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        command.DeletedUserId = userId;

        string? email = await identity.GetUserEmailAsync(userId, ct);
        if (email is null) throw new NotFoundException("User", userId);
        AccountProof proof = new(command.Request.Password, command.Request.GoogleIdToken, command.Request.ConfirmationToken);
        if (await identity.HasPasswordAsync(userId, ct))
        {
            if (string.IsNullOrEmpty(command.Request.Password))
                throw new BusinessRuleViolationException(AccountProofVerifier.PasswordRequiredMessage);
            // D53 (A4): a wrong password counts toward the account's lockout (AS10); a right one clears it.
            string given = command.Request.Password;
            await proofVerifier.ConfirmWithPasswordAsync(
                userId,
                async _ => (await identity.LoginAsync(email, given)).Success,
                WrongPasswordMessage,
                ct);
            command.Method = AccountProof.PasswordMethod;
        }
        else
        {
            await proofVerifier.VerifyPasswordlessAsync(userId, email, AccountActions.DeleteAccount, proof, ct);
            command.Method = proof.Method;
        }

        DateTime now = clock.GetUtcNow().UtcDateTime;

        List<UserSession> devices = await db.UserSessions.Where(s => s.UserId == userId).ToListAsync(ct);
        db.UserSessions.RemoveRange(devices);
        db.UserOnboardingStates.RemoveRange(await db.UserOnboardingStates.Where(o => o.UserId == userId).ToListAsync(ct));
        // IgnoreQueryFilters: soft-deleted rows hold the same personal data and go too (approved usage, architecture.md).
        db.HelpSearchLogs.RemoveRange(
            await db.HelpSearchLogs.IgnoreQueryFilters().Where(h => h.UserId == userId).ToListAsync(ct));
        db.NotificationLogs.RemoveRange(
            await db.NotificationLogs.IgnoreQueryFilters().Where(n => n.RecipientId == userId).ToListAsync(ct));

        foreach (TrafficEvent traffic in await db.TrafficEvents.Where(t => t.UserId == userId).ToListAsync(ct))
            traffic.DetachUser();
        foreach (ContentReport report in await db.ContentReports.Where(r => r.ReporterUserId == userId).ToListAsync(ct))
            report.AnonymiseReporter();

        // IgnoreQueryFilters: a soft-deleted profile is detached too, so no row keeps pointing at the deleted account.
        Artist? artist = await db.Artists.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.UserId == userId, ct);
        artist?.DetachFromAccount(now);

        await identity.DeleteUserAsync(userId, ct);
        await db.SaveChangesAsync(ct);
        // After the save, and not cancelled with the request: the account is gone, so its access tokens stop.
        await sessions.StopAccessTokensAsync(devices.Select(s => s.Id).ToList(), CancellationToken.None);
    }
}

public class DeleteMyAccountValidator : AbstractValidator<DeleteMyAccountCommand>
{
    public DeleteMyAccountValidator()
    {
        RuleFor(x => x.Request)
            .Must(r => new AccountProof(r.Password, r.GoogleIdToken, r.ConfirmationToken).Count == 1)
            .WithMessage(AccountProof.ExactlyOneMessage);
        RuleFor(x => x.Request.Password).MaximumLength(200);
        RuleFor(x => x.Request.GoogleIdToken).MaximumLength(AccountProof.MaxGoogleIdTokenLength);
        RuleFor(x => x.Request.ConfirmationToken).MaximumLength(AccountProof.MaxConfirmationTokenLength);
    }
}
