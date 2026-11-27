using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Commands;

public record RequestSocialVerificationCodeCommand(
    SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform)
    : IRequest<SocialVerificationCodeResponse>, IAuditableCommand
{
    public string AuditAction => AuditActions.SocialVerificationRequested;
    public string AuditTargetType => AuditTargetTypes.Artist;
    public Guid AuditTargetId => SubjectId;
}

public class RequestSocialVerificationCodeHandler(
    IAppDbContext db, ISocialBioCheckerFactory checkerFactory, ICurrentUser currentUser)
    : IRequestHandler<RequestSocialVerificationCodeCommand, SocialVerificationCodeResponse>
{
    private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // excludes 0/O/1/I

    public async Task<SocialVerificationCodeResponse> Handle(
        RequestSocialVerificationCodeCommand request, CancellationToken ct)
    {
        if (request.SubjectType == SocialLinkSubjectType.Artist && request.Platform == SocialPlatform.Instagram)
            throw new BusinessRuleViolationException(
                "Use the artist's own Instagram connect flow (/artists/{id}/instagram/connect-url) instead.");

        await SocialSubjectGuard.EnsureCanActAsync(db, currentUser, request.SubjectType, request.SubjectId, ct);

        if (!checkerFactory.GetChecker(request.Platform).IsSupported)
            throw new BusinessRuleViolationException(
                $"{request.Platform} can't be verified this way — use Connect instead.");

        SocialAccountLink? link = await db.SocialAccountLinks.FirstOrDefaultAsync(
            s => s.SubjectType == request.SubjectType
              && s.SubjectId == request.SubjectId
              && s.Platform == request.Platform, ct);

        if (link is null || string.IsNullOrWhiteSpace(link.Handle))
            throw new BusinessRuleViolationException(
                "Set a handle for this platform before requesting a verification code.");

        string code = $"SYNTH-{GenerateCode()}";
        DateTime expiresAt = DateTime.UtcNow.AddHours(48);

        link.PendingVerificationCode = code;
        link.PendingCodeExpiresAt = expiresAt;
        link.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        return new SocialVerificationCodeResponse(code, expiresAt);
    }

    private static string GenerateCode()
    {
        Span<char> chars = stackalloc char[6];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = CodeChars[RandomNumberGenerator.GetInt32(CodeChars.Length)];
        return new string(chars);
    }
}
