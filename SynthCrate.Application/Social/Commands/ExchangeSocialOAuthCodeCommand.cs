using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Commands;

/// <summary>
/// SubjectType/SubjectId/Platform must already be authenticated by the caller (the API
/// endpoint verifies the signed OAuth `state` param via ISocialOAuthStateSigner before
/// dispatching this command, and GetSocialConnectUrlHandler signed it only after an
/// ownership check) — this handler trusts it, since the OAuth callback is an anonymous
/// redirect with no signed-in user. It still checks that the artist exists and is active.
/// </summary>
public record ExchangeSocialOAuthCodeCommand(
    SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform, string Code)
    : IRequest<Unit>;

public class ExchangeSocialOAuthCodeHandler(
    IAppDbContext db,
    ISocialOAuthProviderFactory providerFactory,
    ITokenEncryptor encryptor,
    ILogger<ExchangeSocialOAuthCodeHandler> logger)
    : IRequestHandler<ExchangeSocialOAuthCodeCommand, Unit>
{
    public async Task<Unit> Handle(ExchangeSocialOAuthCodeCommand request, CancellationToken ct)
    {
        // Approved: anonymous OAuth callback (IgnoreQueryFilters usage kept per extraction 2.1 item 6). The template
        // also refused a suspended studio here; studios went with tenancy (P2), so an inactive artist is refused.
        bool artistActive = await db.Artists
            .IgnoreQueryFilters()
            .AnyAsync(a => a.Id == request.SubjectId && a.DeletedAt == null && a.IsActive, ct);
        if (!artistActive) throw new NotFoundException("Artist", request.SubjectId);

        ISocialOAuthProvider provider = providerFactory.GetProvider(request.Platform);
        if (!provider.IsConfigured)
            throw new ConflictException($"{request.Platform} isn't connected on this server yet.");

        SocialOAuthTokenResponse token = await provider.ExchangeCodeAsync(request.Code, ct);
        string username = await provider.GetUsernameAsync(token.AccessToken, ct);

        SocialAccountLink? link = await db.SocialAccountLinks.FirstOrDefaultAsync(
            s => s.SubjectType == request.SubjectType
              && s.SubjectId == request.SubjectId
              && s.Platform == request.Platform, ct);

        if (link is null)
        {
            link = new SocialAccountLink
            {
                SubjectType = request.SubjectType,
                SubjectId = request.SubjectId,
                Platform = request.Platform,
            };
            db.SocialAccountLinks.Add(link);
        }

        link.Handle = username;
        link.IsVerified = true;
        link.VerifiedAt = DateTime.UtcNow;
        link.VerificationMethod = SocialVerificationMethod.OAuthConnect;
        link.ExternalUserId = token.ExternalUserId;
        link.AlternateExternalUserId = token.AlternateExternalUserId;
        link.PendingVerificationCode = null;
        link.PendingCodeExpiresAt = null;
        link.UpdatedAt = DateTime.UtcNow;

        link.EncryptedToken = encryptor.Encrypt(token.AccessToken);
        link.TokenExpiresAt = token.ExpiresAt;

        // Recorded here rather than through IAuditableCommand: the anonymous callback has no signed-in user for the
        // pipeline behaviour to read. Platform
        // only — never the username (PII).
        db.AuditLogEntries.Add(AuditLogEntry.Create(
            actorUserId: Guid.Empty,
            actorRole: "oauth-callback",
            action: AuditActions.SocialConnectedViaOAuth,
            targetType: AuditTargetTypes.Artist,
            targetId: request.SubjectId,
            metadata: $"{{\"platform\":\"{request.Platform}\"}}"));

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Social OAuth connected for artist {ArtistId}, platform {Platform}",
            request.SubjectId, request.Platform);

        return Unit.Value;
    }
}
