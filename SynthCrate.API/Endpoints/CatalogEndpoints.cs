using MediatR;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Catalog.Search;
using SynthCrate.Application.Seo;
using SynthCrate.Application.Tracks;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Public catalog reads (risk-areas P2+). Anonymous by design: each is a row in architecture.md "AllowAnonymous
/// Exceptions" (visibility rule on every query, public-read rate limit). Admin maintenance of the provenance lists
/// lives under /api/v1/platform (AdminOnly, audited).
/// </summary>
public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder publicGroup = app.MapGroup("/api/v1");
        publicGroup.MapGet("/ai-generators", GetAiGenerators).AllowAnonymous().RequireRateLimiting("public-read");
        publicGroup.MapGet("/tracks", GetPublicTrackList).AllowAnonymous().RequireRateLimiting("public-read");
        publicGroup.MapGet("/tracks/{slug}", GetPublicTrack).AllowAnonymous().RequireRateLimiting("public-read");
        // D50: the genre list every picker reads, families with their sub-genres. Names, slugs and visible counts only.
        publicGroup.MapGet("/catalog/genres", GetGenreOptions).AllowAnonymous().RequireRateLimiting("public-read");
        // D53 (PD85, DS1): catalog search. The text is never logged or stored (the request log has the path only).
        publicGroup.MapGet("/search", SearchCatalog).AllowAnonymous().RequireRateLimiting("public-read");

        RouteGroupBuilder admin = app.MapGroup("/api/v1/platform").RequireAuthorization("AdminOnly");
        admin.MapGet("/ai-generators", GetAdminAiGenerators);
        admin.MapPost("/ai-generators", CreateAiGenerator);
        admin.MapPut("/ai-generators/{id:guid}", UpdateAiGenerator);
        admin.MapGet("/attestation-wordings", GetAttestationWordings);
        admin.MapPost("/attestation-wordings", CreateAttestationWording);
        admin.MapGet("/creators/{artistId:guid}/upload-quota", GetCreatorUploadQuota);
        admin.MapPut("/creators/{artistId:guid}/upload-tier", SetUploadTier);
        admin.MapPut("/creators/{artistId:guid}/upload-limit-override", SetLimitOverride);
        // D19 P3 (DL7): tracks and releases deleted within the restore window, and their restore.
        admin.MapGet("/catalog/deleted", GetDeletedCatalog);
        admin.MapPost("/catalog/tracks/{id:guid}/restore", RestoreDeletedTrack);
        admin.MapPost("/catalog/releases/{id:guid}/restore", RestoreDeletedRelease);
        // D50: the managed genre list (audited). No delete: a genre is switched off and keeps its tracks and its page.
        admin.MapGet("/genres", GetAdminGenres);
        admin.MapPost("/genres", CreateGenre);
        admin.MapPut("/genres/{id:guid}", UpdateGenre);
    }

    private static async Task<IResult> SearchCatalog(ISender mediator, CancellationToken ct, string? q = null, string? type = null, int page = 1) =>
        Results.Ok(await mediator.Send(new SearchCatalogQuery(q, type, page), ct));

    private static async Task<IResult> GetGenreOptions(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetGenreOptionsQuery(), ct));

    private static async Task<IResult> GetAdminGenres(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAdminGenresQuery(), ct));

    private static async Task<IResult> CreateGenre(CreateGenreRequest request, ISender mediator, CancellationToken ct)
    {
        AdminGenreResponse result = await mediator.Send(new CreateGenreCommand(request), ct);
        return Results.Created($"/api/v1/platform/genres/{result.Id}", result);
    }

    private static async Task<IResult> UpdateGenre(Guid id, UpdateGenreRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateGenreCommand(id, request), ct));

    private static async Task<IResult> GetDeletedCatalog(ISender mediator, CancellationToken ct, int page = 1, int pageSize = 25) =>
        Results.Ok(await mediator.Send(new GetDeletedCatalogQuery(page, pageSize), ct));

    private static async Task<IResult> RestoreDeletedTrack(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RestoreDeletedTrackCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RestoreDeletedRelease(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RestoreDeletedReleaseCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetAiGenerators(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAiGeneratorsQuery(), ct));

    /// <summary>
    /// Every publicly visible track, paged, filtered and sorted (UX2 home page, UX4 `/discover`, D24 sort, D37 AI
    /// involvement, D53 release date). Not cached,
    /// so a takedown shows at once.
    /// </summary>
    private static async Task<IResult> GetPublicTrackList(
        ISender mediator, CancellationToken ct, int page = 1, int pageSize = 12, string? genre = null, string? generator = null, string? vocals = null,
        string? sort = null, string? classification = null, string? released = null) =>
        Results.Ok(await mediator.Send(new GetPublicTrackListQuery(page, pageSize, genre, generator, vocals, sort, classification, released), ct));

    private static async Task<IResult> GetPublicTrack(string slug, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetPublicTrackQuery(slug), ct));

    private static async Task<IResult> GetAdminAiGenerators(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAdminAiGeneratorsQuery(), ct));

    private static async Task<IResult> CreateAiGenerator(CreateAiGeneratorRequest request, ISender mediator, CancellationToken ct)
    {
        AdminAiGeneratorResponse result = await mediator.Send(new CreateAiGeneratorCommand(request), ct);
        return Results.Created($"/api/v1/platform/ai-generators/{result.Id}", result);
    }

    private static async Task<IResult> UpdateAiGenerator(Guid id, UpdateAiGeneratorRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateAiGeneratorCommand(id, request), ct));

    private static async Task<IResult> GetAttestationWordings(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAttestationWordingsQuery(), ct));

    private static async Task<IResult> GetCreatorUploadQuota(Guid artistId, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetCreatorUploadQuotaQuery(artistId), ct));

    private static async Task<IResult> SetUploadTier(Guid artistId, SetUploadTrustTierRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new SetUploadTrustTierCommand(artistId, request), ct));

    private static async Task<IResult> SetLimitOverride(Guid artistId, SetCreatorLimitOverrideRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new SetCreatorLimitOverrideCommand(artistId, request), ct));

    private static async Task<IResult> CreateAttestationWording(CreateAttestationWordingRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new CreateAttestationWordingCommand(request), ct));
}
