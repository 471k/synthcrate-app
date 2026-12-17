using MediatR;
using SynthCrate.Application.Previews;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Preview links (PD140, PD141). The public read is anonymous (architecture.md "AllowAnonymous Exceptions": the visibility
/// rule, the <c>preview</c> rate limit per IP prefix, a 5-minute presigned link, no listing endpoint, the kill switch
/// answers 404). The creator read goes through the ownership guard. Both answer <c>Cache-Control: no-store</c>: a
/// link expires, so neither a browser nor a proxy may keep it.
/// </summary>
public static class PreviewEndpoints
{
    public static void MapPreviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/tracks/{slug}/preview", GetTrackPreview).AllowAnonymous().RequireRateLimiting("preview");
        app.MapGet("/api/v1/creator/tracks/{id:guid}/preview", GetCreatorTrackPreview).RequireAuthorization("CreatorAndAbove");
    }

    private static async Task<IResult> GetTrackPreview(string slug, HttpContext http, ISender mediator, CancellationToken ct)
    {
        TrackPreviewResponse preview = await mediator.Send(new GetTrackPreviewQuery(slug), ct);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(preview);
    }

    private static async Task<IResult> GetCreatorTrackPreview(Guid id, HttpContext http, ISender mediator, CancellationToken ct)
    {
        TrackPreviewResponse preview = await mediator.Send(new GetCreatorTrackPreviewQuery(id), ct);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(preview);
    }
}
