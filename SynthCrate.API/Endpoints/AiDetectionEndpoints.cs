using MediatR;
using SynthCrate.Application.AiDetection;
using SynthCrate.Contracts.Requests;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// AI detection, admin side (AI detection P3.2): the status card, the scans table and one scan, a manual rescan and the
/// public-score visibility override. All <c>AdminOnly</c>; the two writes are audited. The creator routes live in
/// <see cref="CreatorCatalogEndpoints"/>; the public score rides on <c>GET /api/v1/tracks/{slug}</c>.
/// </summary>
public static class AiDetectionEndpoints
{
    public static void MapAiDetectionEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder admin = app.MapGroup("/api/v1/platform").RequireAuthorization("AdminOnly");
        admin.MapGet("/ai-detection/status", GetStatus);
        admin.MapGet("/ai-detection/scans", ListScans);
        admin.MapGet("/ai-detection/scans/{id:guid}", GetScan);
        admin.MapPost("/tracks/{id:guid}/ai-detection/rescan", Rescan);
        admin.MapPut("/tracks/{id:guid}/ai-detection/visibility", SetVisibility);
    }

    private static async Task<IResult> GetStatus(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAiDetectionStatusQuery(), ct));

    private static async Task<IResult> ListScans(ISender mediator, CancellationToken ct, string? status = null, Guid? trackId = null, int page = 1) =>
        Results.Ok(await mediator.Send(new ListAiScansQuery(status, trackId, page), ct));

    private static async Task<IResult> GetScan(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAiScanQuery(id), ct));

    private static async Task<IResult> Rescan(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new AdminRescanTrackCommand(id), ct));

    private static async Task<IResult> SetVisibility(Guid id, SetAiScoreVisibilityRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new SetAiScoreVisibilityCommand(id, request.Hidden, request.Reason), ct);
        return Results.NoContent();
    }
}
