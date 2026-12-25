using MediatR;
using SynthCrate.Application.Files.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class FileEndpoints
{
    public static void MapFileEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/files")
            .RequireAuthorization();

        group.MapPost("presign", GetPresignedUrl).RequireAuthorization("ListenerAndAbove").RequireRateLimiting("support-attachment");
    }

    private static async Task<IResult> GetPresignedUrl(
        PresignUploadRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        PresignUploadResponse result = await mediator.Send(new GetPresignedUploadUrlQuery(request), ct);
        return Results.Ok(result);
    }
}
