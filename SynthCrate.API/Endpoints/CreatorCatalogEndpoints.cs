using MediatR;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Catalog.Commands;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Catalog.Queries;
using SynthCrate.Application.Tracks;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// A creator's own releases and tracks (risk-areas P1). Ownership: CatalogOwnershipGuard in each handler (404 for
/// someone else's row, admin passes); a suspended creator is refused (403).
/// </summary>
public static class CreatorCatalogEndpoints
{
    public static void MapCreatorCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/creator");

        group.MapPost("/releases", CreateRelease).RequireAuthorization("CreatorAndAbove");
        group.MapPut("/releases/{id:guid}", UpdateRelease).RequireAuthorization("CreatorAndAbove");
        // D19: delete a release (with its tracks) or a track; soft delete, ownership guard (404), 409 under moderation.
        group.MapDelete("/releases/{id:guid}", DeleteRelease).RequireAuthorization("CreatorAndAbove");
        group.MapDelete("/tracks/{id:guid}", DeleteTrack).RequireAuthorization("CreatorAndAbove");
        // D18: release cover art (start → browser PUT → complete; remove), image rate limits (CV5).
        group.MapPost("/releases/{id:guid}/cover/upload", StartCoverUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("image-presign");
        group.MapPost("/releases/{id:guid}/cover/complete", CompleteCoverUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("image-complete");
        group.MapDelete("/releases/{id:guid}/cover", RemoveCover)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("image-complete");
        group.MapPost("/tracks", CreateTrack).RequireAuthorization("CreatorAndAbove").RequireRateLimiting("track-create");
        group.MapPut("/tracks/{id:guid}", UpdateTrack).RequireAuthorization("CreatorAndAbove");
        group.MapGet("/releases", GetMyReleases).RequireAuthorization("CreatorAndAbove");
        group.MapGet("/tracks/{id:guid}", GetTrack).RequireAuthorization("CreatorAndAbove");
        group.MapGet("/tracks/{id:guid}/provenance", GetProvenance).RequireAuthorization("CreatorAndAbove");
        group.MapPut("/tracks/{id:guid}/provenance", SaveProvenance).RequireAuthorization("CreatorAndAbove");
        group.MapPost("/tracks/{id:guid}/publish", PublishTrack).RequireAuthorization("CreatorAndAbove");
        group.MapPost("/tracks/{id:guid}/original-upload", StartUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("upload-presign");
        group.MapPost("/tracks/{id:guid}/original-upload/complete", CompleteUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("upload-complete");
        group.MapGet("/upload-quota", GetMyUploadQuota).RequireAuthorization("CreatorAndAbove");
        // AI detection P3.2: the creator's scan view of an owned track (ownership guard: 404 for others).
        group.MapGet("/tracks/{id:guid}/ai-detection", GetAiDetection).RequireAuthorization("CreatorAndAbove");
        // AI detection P4: one open review per track (409 otherwise), per-user rate limit reused from track creation.
        group.MapPost("/tracks/{id:guid}/ai-detection/review-request", RequestAiReview)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("track-create");
    }

    private static async Task<IResult> CreateRelease(CreateReleaseRequest request, ISender mediator, CancellationToken ct)
    {
        CreatorReleaseResponse result = await mediator.Send(new CreateReleaseCommand(request), ct);
        return Results.Created($"/api/v1/creator/releases/{result.Id}", result);
    }

    private static async Task<IResult> UpdateRelease(Guid id, UpdateReleaseRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateReleaseCommand(id, request), ct));

    private static async Task<IResult> DeleteRelease(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new DeleteReleaseCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteTrack(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new DeleteTrackCommand(id), ct);
        return Results.NoContent();
    }
    private static async Task<IResult> StartCoverUpload(
        Guid id, StartReleaseCoverUploadRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new StartReleaseCoverUploadCommand(id, request.ContentType), ct));

    private static async Task<IResult> CompleteCoverUpload(
        Guid id, CompleteReleaseCoverUploadRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new CompleteReleaseCoverUploadCommand(id, request.UploadId), ct));

    private static async Task<IResult> RemoveCover(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new RemoveReleaseCoverCommand(id), ct));

    private static async Task<IResult> CreateTrack(CreateTrackRequest request, ISender mediator, CancellationToken ct)
    {
        CreatorTrackResponse result = await mediator.Send(new CreateTrackCommand(request), ct);
        return Results.Created($"/api/v1/creator/tracks/{result.Id}", result);
    }

    private static async Task<IResult> UpdateTrack(Guid id, UpdateTrackRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateTrackCommand(id, request), ct));

    private static async Task<IResult> GetMyReleases(ISender mediator, CancellationToken ct, int page = 1, int pageSize = 20) =>
        Results.Ok(await mediator.Send(new GetMyReleasesQuery(page, pageSize), ct));

    private static async Task<IResult> GetAiDetection(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetCreatorAiDetectionQuery(id), ct));

    private static async Task<IResult> RequestAiReview(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RequestAiReviewCommand(id), ct);
        return Results.Accepted();
    }

    private static async Task<IResult> GetTrack(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetCreatorTrackQuery(id), ct));

    private static async Task<IResult> GetProvenance(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetTrackProvenanceQuery(id), ct));

    private static async Task<IResult> SaveProvenance(Guid id, SaveTrackProvenanceRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new SaveTrackProvenanceCommand(id, request), ct));

    private static async Task<IResult> PublishTrack(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new PublishTrackCommand(id), ct));

    private static async Task<IResult> StartUpload(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new StartOriginalUploadCommand(id), ct));

    private static async Task<IResult> CompleteUpload(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new CompleteOriginalUploadCommand(id), ct));

    private static async Task<IResult> GetMyUploadQuota(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetMyUploadQuotaQuery(), ct));
}
