using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Commands;

/// <summary>
/// Sets/updates the display handle an owner has typed for a platform — needed before
/// the manual bio-code flow can check anything (the checker needs to know which
/// profile to look at), and also used to correct a handle before reconnecting via
/// OAuth. Changing the handle on an already-verified link un-verifies it: the old
/// verification proved ownership of the *previous* handle, not this one.
/// </summary>
public record UpdateSocialHandleCommand(
    SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform, string Handle)
    : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => AuditActions.SocialHandleUpdated;
    public string AuditTargetType => AuditTargetTypes.Artist;
    public Guid AuditTargetId => SubjectId;
}

public class UpdateSocialHandleHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateSocialHandleCommand, Unit>
{
    public async Task<Unit> Handle(UpdateSocialHandleCommand request, CancellationToken ct)
    {
        if (request.SubjectType == SocialLinkSubjectType.Artist && request.Platform == SocialPlatform.Instagram)
            throw new BusinessRuleViolationException(
                "Use the artist's own Instagram connect flow (/artists/{id}/instagram/connect-url) instead.");

        await SocialSubjectGuard.EnsureCanActAsync(db, currentUser, request.SubjectType, request.SubjectId, ct);

        string handle = request.Handle.TrimStart('@').Trim();

        SocialAccountLink? link = await db.SocialAccountLinks.FirstOrDefaultAsync(
            s => s.SubjectType == request.SubjectType
              && s.SubjectId == request.SubjectId
              && s.Platform == request.Platform, ct);

        if (link is null)
        {
            db.SocialAccountLinks.Add(new SocialAccountLink
            {
                SubjectType = request.SubjectType,
                SubjectId = request.SubjectId,
                Platform = request.Platform,
                Handle = handle,
            });
        }
        else if (!string.Equals(link.Handle, handle, StringComparison.Ordinal))
        {
            link.Handle = handle;
            link.IsVerified = false;
            link.VerifiedAt = null;
            link.VerificationMethod = null;
            link.PendingVerificationCode = null;
            link.PendingCodeExpiresAt = null;
            link.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
