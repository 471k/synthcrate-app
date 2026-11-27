using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Commands;

public record DisconnectSocialAccountCommand(SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform)
    : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => AuditActions.SocialDisconnected;
    public string AuditTargetType => AuditTargetTypes.Artist;
    public Guid AuditTargetId => SubjectId;
}

public class DisconnectSocialAccountHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<DisconnectSocialAccountCommand, Unit>
{
    public async Task<Unit> Handle(DisconnectSocialAccountCommand request, CancellationToken ct)
    {
        if (request.SubjectType == SocialLinkSubjectType.Artist && request.Platform == SocialPlatform.Instagram)
            throw new BusinessRuleViolationException(
                "Use the artist's own Instagram disconnect flow (/artists/{id}/instagram/disconnect) instead — " +
                "it also deactivates the underlying InstagramConnection, which this generic path never touches.");

        await SocialSubjectGuard.EnsureCanActAsync(db, currentUser, request.SubjectType, request.SubjectId, ct);

        SocialAccountLink? link = await db.SocialAccountLinks.FirstOrDefaultAsync(
            s => s.SubjectType == request.SubjectType
              && s.SubjectId == request.SubjectId
              && s.Platform == request.Platform, ct);

        if (link is not null)
        {
            // Clears verification only — keeps Handle so the owner doesn't lose their
            // last-known handle display, mirrors DisconnectInstagramCommand's
            // IsActive=false-not-delete approach for the analogous InstagramConnection row.
            link.IsVerified = false;
            link.VerifiedAt = null;
            link.VerificationMethod = null;
            link.ExternalUserId = null;
            link.AlternateExternalUserId = null;
            link.EncryptedToken = null;
            link.TokenExpiresAt = null;
            link.PendingVerificationCode = null;
            link.PendingCodeExpiresAt = null;
            link.UpdatedAt = DateTime.UtcNow;

            await db.SaveChangesAsync(ct);
        }

        return Unit.Value;
    }
}
