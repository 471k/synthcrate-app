using MediatR;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Plays;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Plays;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Play ingestion, charts and play statistics (risk-areas P4). The two play endpoints and the chart read are
/// anonymous (architecture.md "AllowAnonymous Exceptions": signed single-use tokens, the visibility rule, a rate limit,
/// and the ingestion switch). Creator statistics go through the ownership guard; the exclusion inspector and staff
/// picks are AdminOnly and the staff-pick writes are audited.
/// </summary>
public static class PlayEndpoints
{
    public static void MapPlayEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder plays = app.MapGroup("/api/v1/plays");
        plays.MapPost("/start", StartPlay).AllowAnonymous().RequireRateLimiting("plays");
        plays.MapPost("/complete", CompletePlay).AllowAnonymous().RequireRateLimiting("plays");

        app.MapGet("/api/v1/charts/{type}", GetChart).AllowAnonymous().RequireRateLimiting("public-read");

        app.MapGet("/api/v1/creator/tracks/{id:guid}/stats", GetTrackStats).RequireAuthorization("CreatorAndAbove");

        RouteGroupBuilder admin = app.MapGroup("/api/v1/platform").RequireAuthorization("AdminOnly");
        admin.MapGet("/tracks/{id:guid}/play-exclusions", GetPlayExclusions);
        admin.MapGet("/staff-picks", GetStaffPicks);
        admin.MapPost("/staff-picks", AddStaffPick);
        admin.MapDelete("/staff-picks/{id:guid}", RemoveStaffPick);
    }

    private static async Task<IResult> StartPlay(StartPlayRequest request, ISender mediator, CancellationToken ct)
    {
        PlaySource source = PlaySource.Web;
        if (request.Source is not null && !Enum.TryParse(request.Source, ignoreCase: true, out source))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["source"] = ["Source must be Web, Embed or Api."] });
        return Results.Ok(await mediator.Send(new StartPlayCommand(request.TrackId, source), ct));
    }

    private static async Task<IResult> CompletePlay(CompletePlayRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new CompletePlayCommand(request.PlayToken, request.ListenedMs, request.ClientEventId), ct);
        return Results.Accepted();
    }

    private static async Task<IResult> GetChart(
        string type, string? genre, int? after, int? limit, HttpContext http, ISender mediator, CancellationToken ct)
    {
        if (!TryParseChartType(type, out ChartType chartType)) return Results.NotFound();
        ChartResponse chart = await mediator.Send(new GetChartQuery(chartType, genre, after, limit ?? 50), ct);
        // Charts change at most once a day; a short shared cache keeps crawler and listener traffic off the database.
        http.Response.Headers.CacheControl = "public, max-age=300";
        return Results.Ok(chart);
    }

    /// <summary>Accepts the enum name or a URL slug: top-100, genre-top-100, hype, staff-picks.</summary>
    public static bool TryParseChartType(string value, out ChartType chartType)
    {
        chartType = value.ToLowerInvariant() switch
        {
            "top-100" or "overalltop100" => ChartType.OverallTop100,
            "genre-top-100" or "genretop100" => ChartType.GenreTop100,
            "hype" => ChartType.Hype,
            "staff-picks" or "staffpicks" => ChartType.StaffPicks,
            _ => (ChartType)(-1),
        };
        return Enum.IsDefined(chartType);
    }

    private static async Task<IResult> GetTrackStats(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetTrackStatsQuery(id), ct));

    private static async Task<IResult> GetPlayExclusions(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetTrackPlayExclusionsQuery(id), ct));

    private static async Task<IResult> GetStaffPicks(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetStaffPicksQuery(), ct));

    private static async Task<IResult> AddStaffPick(AddStaffPickRequest request, ISender mediator, CancellationToken ct)
    {
        StaffPickResponse result = await mediator.Send(new AddStaffPickCommand(request.TrackSlug), ct);
        return Results.Created($"/api/v1/platform/staff-picks/{result.Id}", result);
    }

    private static async Task<IResult> RemoveStaffPick(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RemoveStaffPickCommand(id), ct);
        return Results.NoContent();
    }
}
