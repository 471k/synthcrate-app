using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Commands;

public record VerifySocialBioCodeCommand(
    SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform)
    : IRequest<SocialVerifyResultResponse>, IAuditableCommand
{
    public string AuditAction => AuditActions.SocialVerificationAttempted;
    public string AuditTargetType => AuditTargetTypes.Artist;
    public Guid AuditTargetId => SubjectId;
}

public class VerifySocialBioCodeHandler(
    IAppDbContext db,
    ISocialBioCheckerFactory checkerFactory,
    ICurrentUser currentUser,
    ILogger<VerifySocialBioCodeHandler> logger)
    : IRequestHandler<VerifySocialBioCodeCommand, SocialVerifyResultResponse>
{
    public async Task<SocialVerifyResultResponse> Handle(
        VerifySocialBioCodeCommand request, CancellationToken ct)
    {
        if (request.SubjectType == SocialLinkSubjectType.Artist && request.Platform == SocialPlatform.Instagram)
            throw new BusinessRuleViolationException(
                "Use the artist's own Instagram connect flow (/artists/{id}/instagram/connect-url) instead.");

        await SocialSubjectGuard.EnsureCanActAsync(db, currentUser, request.SubjectType, request.SubjectId, ct);

        ISocialBioChecker checker = checkerFactory.GetChecker(request.Platform);
        if (!checker.IsSupported)
            throw new BusinessRuleViolationException(
                $"{request.Platform} can't be verified this way — use Connect instead.");

        SocialAccountLink? link = await db.SocialAccountLinks.FirstOrDefaultAsync(
            s => s.SubjectType == request.SubjectType
              && s.SubjectId == request.SubjectId
              && s.Platform == request.Platform, ct);

        if (link?.PendingVerificationCode is null || link.PendingCodeExpiresAt is null)
            throw new BusinessRuleViolationException("Request a new code and try again.");

        if (link.PendingCodeExpiresAt < DateTime.UtcNow)
            throw new BusinessRuleViolationException("Your verification code has expired. Request a new code and try again.");

        bool found = await checker.BioContainsCodeAsync(link.Handle, link.PendingVerificationCode, ct);

        if (!found)
        {
            // Don't clear the pending code on a miss — the code may take a minute to
            // propagate on the platform's side; let the owner retry without re-requesting.
            return new SocialVerifyResultResponse(
                false, "We couldn't find that code in the bio yet. It can take a minute to update — try again shortly.");
        }

        link.IsVerified = true;
        link.VerifiedAt = DateTime.UtcNow;
        link.VerificationMethod = SocialVerificationMethod.ManualBioCode;
        link.PendingVerificationCode = null;
        link.PendingCodeExpiresAt = null;
        link.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Social link verified via manual bio code for artist {ArtistId}, platform {Platform}",
            request.SubjectId, request.Platform);

        return new SocialVerifyResultResponse(true, null);
    }
}
