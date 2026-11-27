using MediatR;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Application.Social.Queries;
using SynthCrate.Contracts.Requests.Social;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.API.Endpoints;

public static class SocialEndpoints
{
    public static void MapSocialEndpoints(this IEndpointRouteBuilder app)
    {
        // Artist subject: CreatorAndAbove, with every mutating handler pinning an artist caller to
        // their own profile via ArtistOwnershipGuard (the tenant filter alone would let an artist
        // act on a colleague). The studio subject's routes went with the studio features (Phi, 2026-11-25).
        RouteGroupBuilder artistGroup = app.MapGroup("/api/v1/artists/{id:guid}/social")
            .RequireAuthorization();

        artistGroup.MapGet("/", (Guid id, ISender m, CancellationToken ct) =>
            GetLinks(SocialLinkSubjectType.Artist, id, m, ct)).RequireAuthorization("CreatorAndAbove");
        artistGroup.MapGet("/{platform}/connect-url", (Guid id, string platform, ISender m, CancellationToken ct) =>
            GetConnectUrl(SocialLinkSubjectType.Artist, id, platform, m, ct)).RequireAuthorization("CreatorAndAbove");
        artistGroup.MapPut("/{platform}/handle", (Guid id, string platform, UpdateSocialHandleRequest req, ISender m, CancellationToken ct) =>
            UpdateHandle(SocialLinkSubjectType.Artist, id, platform, req, m, ct)).RequireAuthorization("CreatorAndAbove");
        artistGroup.MapPost("/{platform}/request-code", (Guid id, string platform, ISender m, CancellationToken ct) =>
            RequestCode(SocialLinkSubjectType.Artist, id, platform, m, ct)).RequireAuthorization("CreatorAndAbove");
        artistGroup.MapPost("/{platform}/verify-code", (Guid id, string platform, ISender m, CancellationToken ct) =>
            VerifyCode(SocialLinkSubjectType.Artist, id, platform, m, ct)).RequireAuthorization("CreatorAndAbove");
        artistGroup.MapDelete("/{platform}/disconnect", (Guid id, string platform, ISender m, CancellationToken ct) =>
            Disconnect(SocialLinkSubjectType.Artist, id, platform, m, ct)).RequireAuthorization("CreatorAndAbove");

    }

    /// <summary>
    /// Public OAuth callback shared by TikTok/Facebook/X/YouTube and studio-Instagram —
    /// artist-Instagram keeps using the existing /api/v1/instagram/callback endpoint
    /// unchanged (see ExchangeInstagramCodeCommand). Not authenticated; the signed
    /// `state` param is what's trusted, not the caller or the {platform} route value.
    /// </summary>
    public static void MapSocialCallbackEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/social/{platform}/callback", HandleCallback)
            .AllowAnonymous()
            .RequireRateLimiting("public-write");
    }

    private static string BuildBasePath(SocialLinkSubjectType subjectType, Guid subjectId) =>
        $"artists/{subjectId}";

    private static bool TryParsePlatform(string raw, out SocialPlatform platform) =>
        Enum.TryParse(raw, ignoreCase: true, out platform) && Enum.IsDefined(platform);

    private static async Task<IResult> GetLinks(
        SocialLinkSubjectType subjectType, Guid id, ISender mediator, CancellationToken ct)
    {
        List<SocialLinkStatusResponse> result =
            await mediator.Send(new GetSocialLinksQuery(subjectType, id), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetConnectUrl(
        SocialLinkSubjectType subjectType, Guid id, string platformRaw, ISender mediator, CancellationToken ct)
    {
        if (!TryParsePlatform(platformRaw, out SocialPlatform platform))
            return Results.BadRequest("Unrecognized platform.");

        SocialConnectUrlResponse result =
            await mediator.Send(new GetSocialConnectUrlQuery(subjectType, id, platform), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateHandle(
        SocialLinkSubjectType subjectType, Guid id, string platformRaw,
        UpdateSocialHandleRequest request, ISender mediator, CancellationToken ct)
    {
        if (!TryParsePlatform(platformRaw, out SocialPlatform platform))
            return Results.BadRequest("Unrecognized platform.");

        await mediator.Send(new UpdateSocialHandleCommand(subjectType, id, platform, request.Handle), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RequestCode(
        SocialLinkSubjectType subjectType, Guid id, string platformRaw, ISender mediator, CancellationToken ct)
    {
        if (!TryParsePlatform(platformRaw, out SocialPlatform platform))
            return Results.BadRequest("Unrecognized platform.");

        SocialVerificationCodeResponse result =
            await mediator.Send(new RequestSocialVerificationCodeCommand(subjectType, id, platform), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> VerifyCode(
        SocialLinkSubjectType subjectType, Guid id, string platformRaw, ISender mediator, CancellationToken ct)
    {
        if (!TryParsePlatform(platformRaw, out SocialPlatform platform))
            return Results.BadRequest("Unrecognized platform.");

        SocialVerifyResultResponse result =
            await mediator.Send(new VerifySocialBioCodeCommand(subjectType, id, platform), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> Disconnect(
        SocialLinkSubjectType subjectType, Guid id, string platformRaw, ISender mediator, CancellationToken ct)
    {
        if (!TryParsePlatform(platformRaw, out SocialPlatform platform))
            return Results.BadRequest("Unrecognized platform.");

        await mediator.Send(new DisconnectSocialAccountCommand(subjectType, id, platform), ct);
        return Results.NoContent();
    }

    // internal (not private) so the denial-redirect branches are unit-testable.
    internal static async Task<IResult> HandleCallback(
        string platform,
        string? code,
        string? state,
        string? error,
        ISender mediator,
        ISocialOAuthStateSigner stateSigner,
        IAppSettings appSettings,
        CancellationToken ct)
    {
        if (error is not null || code is null)
        {
            // The provider echoes `state` back on denial, so land on the subject's own page when
            // it decodes; fall back to the artists list otherwise.
            if (state is not null && stateSigner.TryValidate(
                    state, out SocialLinkSubjectType deniedSubjectType, out Guid deniedSubjectId, out SocialPlatform deniedPlatform))
            {
                string deniedBasePath = BuildBasePath(deniedSubjectType, deniedSubjectId);
                return Results.Redirect($"{appSettings.BaseUrl}/{deniedBasePath}?social=denied&platform={deniedPlatform}");
            }

            return Results.Redirect($"{appSettings.BaseUrl}/artists?social=denied&platform={Uri.EscapeDataString(platform)}");
        }

        if (state is null || !stateSigner.TryValidate(state, out SocialLinkSubjectType subjectType, out Guid subjectId, out SocialPlatform signedPlatform))
            return Results.BadRequest("Invalid state parameter.");

        string basePath = BuildBasePath(subjectType, subjectId);

        try
        {
            await mediator.Send(
                new ExchangeSocialOAuthCodeCommand(subjectType, subjectId, signedPlatform, code), ct);
        }
        catch (Exception)
        {
            return Results.Redirect($"{appSettings.BaseUrl}/{basePath}?social=error&platform={signedPlatform}");
        }

        return Results.Redirect($"{appSettings.BaseUrl}/{basePath}?social=connected&platform={signedPlatform}");
    }
}
