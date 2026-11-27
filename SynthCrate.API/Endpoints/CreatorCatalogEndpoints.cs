using MediatR;
using SynthCrate.Application.Catalog.Commands;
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
        group.MapPost("/tracks", CreateTrack).RequireAuthorization("CreatorAndAbove");
        group.MapPut("/tracks/{id:guid}", UpdateTrack).RequireAuthorization("CreatorAndAbove");
    }

    private static async Task<IResult> CreateRelease(CreateReleaseRequest request, ISender mediator, CancellationToken ct)
    {
        CreatorReleaseResponse result = await mediator.Send(new CreateReleaseCommand(request), ct);
        return Results.Created($"/api/v1/creator/releases/{result.Id}", result);
    }

    private static async Task<IResult> UpdateRelease(Guid id, UpdateReleaseRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateReleaseCommand(id, request), ct));

    private static async Task<IResult> CreateTrack(CreateTrackRequest request, ISender mediator, CancellationToken ct)
    {
        CreatorTrackResponse result = await mediator.Send(new CreateTrackCommand(request), ct);
        return Results.Created($"/api/v1/creator/tracks/{result.Id}", result);
    }

    private static async Task<IResult> UpdateTrack(Guid id, UpdateTrackRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new UpdateTrackCommand(id, request), ct));
}
