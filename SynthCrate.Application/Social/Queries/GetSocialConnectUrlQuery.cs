using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social.Queries;

public record GetSocialConnectUrlQuery(SocialLinkSubjectType SubjectType, Guid SubjectId, SocialPlatform Platform)
    : IRequest<SocialConnectUrlResponse>;

public class GetSocialConnectUrlHandler(
    IAppDbContext db,
    ISocialOAuthProviderFactory providerFactory,
    ISocialOAuthStateSigner stateSigner,
    ICurrentUser currentUser)
    : IRequestHandler<GetSocialConnectUrlQuery, SocialConnectUrlResponse>
{
    public async Task<SocialConnectUrlResponse> Handle(GetSocialConnectUrlQuery request, CancellationToken ct)
    {
        if (request.SubjectType == SocialLinkSubjectType.Artist && request.Platform == SocialPlatform.Instagram)
            throw new BusinessRuleViolationException(
                "Use the artist's own Instagram connect flow (/artists/{id}/instagram/connect-url) instead.");

        await SocialSubjectGuard.EnsureCanActAsync(db, currentUser, request.SubjectType, request.SubjectId, ct);

        ISocialOAuthProvider provider = providerFactory.GetProvider(request.Platform);
        if (!provider.IsConfigured)
            throw new ConflictException($"{request.Platform} isn't connected on this server yet.");

        string state = stateSigner.Sign(request.SubjectType, request.SubjectId, request.Platform);
        return new SocialConnectUrlResponse(provider.BuildAuthorizationUrl(state));
    }
}
