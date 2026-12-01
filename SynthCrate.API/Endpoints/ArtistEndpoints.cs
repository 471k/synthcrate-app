using MediatR;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Artists.Images;
using SynthCrate.Application.Artists.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class ArtistEndpoints
{
    // D16: the two profile images; anything else in the {kind} segment doesn't match the route (404).
    private const string KindRoute = "{kind:regex(^(photo|header)$)}";

    public static void MapArtistEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/artists")
            .RequireAuthorization();

        group.MapGet("me", GetMyArtist).RequireAuthorization("CreatorAndAbove");
        // Owner or admin only since D16 (CP6): the handler's OwnershipGuard answers 404 to everyone else, listeners included.
        group.MapGet("{id:guid}", GetArtist).RequireAuthorization("ListenerAndAbove");
        group.MapPut("{id:guid}", UpdateArtist).RequireAuthorization("CreatorAndAbove");

        // Profile photo and header image (D16 P3): start → browser PUT to storage → complete; remove.
        group.MapPost($"{{id:guid}}/images/{KindRoute}/upload", StartImageUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("upload-presign");
        group.MapPost($"{{id:guid}}/images/{KindRoute}/complete", CompleteImageUpload)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("upload-complete");
        group.MapDelete($"{{id:guid}}/images/{KindRoute}", RemoveImage)
             .RequireAuthorization("CreatorAndAbove").RequireRateLimiting("upload-complete");
    }

    private static async Task<IResult> GetMyArtist(
        ISender mediator,
        CancellationToken ct)
    {
        ArtistResponse result = await mediator.Send(new GetMyArtistQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetArtist(
        Guid id,
        ISender mediator,
        CancellationToken ct)
    {
        ArtistResponse result = await mediator.Send(new GetArtistQuery(id), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateArtist(
        Guid id,
        UpdateArtistRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        ArtistResponse result = await mediator.Send(new UpdateArtistCommand(id, request), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> StartImageUpload(
        Guid id, string kind, StartProfileImageUploadRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new StartProfileImageUploadCommand(id, ToKind(kind), request.ContentType), ct));

    private static async Task<IResult> CompleteImageUpload(
        Guid id, string kind, CompleteProfileImageUploadRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new CompleteProfileImageUploadCommand(id, ToKind(kind), request.UploadId), ct));

    private static async Task<IResult> RemoveImage(Guid id, string kind, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new RemoveProfileImageCommand(id, ToKind(kind)), ct));

    // The route constraint admits only "photo" and "header".
    private static ProfileImageKind ToKind(string kind) =>
        kind == "header" ? ProfileImageKind.Header : ProfileImageKind.Photo;
}
