using MediatR;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Artists.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class ArtistEndpoints
{
    public static void MapArtistEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/artists")
            .RequireAuthorization();

        group.MapGet("me", GetMyArtist).RequireAuthorization("CreatorAndAbove");
        group.MapGet("{id:guid}", GetArtist).RequireAuthorization("ListenerAndAbove");
        group.MapPut("{id:guid}", UpdateArtist).RequireAuthorization("CreatorAndAbove");
        group.MapPut("{id:guid}/portfolio-images", UpdatePortfolio).RequireAuthorization("CreatorAndAbove");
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

    private static async Task<IResult> UpdatePortfolio(
        Guid id,
        UpdateArtistPortfolioRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        ArtistResponse result = await mediator.Send(new UpdateArtistPortfolioCommand(id, request), ct);
        return Results.Ok(result);
    }

}
