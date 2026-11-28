using MediatR;
using SynthCrate.Application.AudioCost;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Admin audio cost tools (risk-areas P7.4), all AdminOnly and read-only: the scenario estimator (query string in,
/// estimate out), metering from real rows, and the budget guardrail's last result for the banner.
/// </summary>
public static class AudioCostEndpoints
{
    public static void MapAudioCostEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder admin = app.MapGroup("/api/v1/platform/audio-cost").RequireAuthorization("AdminOnly");
        admin.MapGet("/estimate", GetEstimate);
        admin.MapGet("/metering", GetMetering);
        admin.MapGet("/status", GetStatus);
    }

    private static async Task<IResult> GetEstimate(
        ISender mediator, CancellationToken ct,
        int trackCount = 0, decimal averageOriginalMb = 0, string? renditionKbps = null, decimal averageTrackSeconds = 0,
        long monthlyPlays = 0, decimal listenFraction = 0, decimal cacheHitRatio = 0, int segmentSeconds = 0,
        decimal infrequentAccessShare = 0, int newTracksPerMonth = 0, decimal infrequentAccessRetrievalGb = 0,
        decimal transcodeRealtimeFactor = 0)
    {
        List<int> kbps = [];
        foreach (string part in (renditionKbps ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out int value)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["renditionKbps"] = ["Use whole numbers separated by commas."] });
            kbps.Add(value);
        }
        AudioCostScenario scenario = new(trackCount, averageOriginalMb, kbps, averageTrackSeconds, monthlyPlays, listenFraction, cacheHitRatio,
            segmentSeconds, infrequentAccessShare, newTracksPerMonth, infrequentAccessRetrievalGb, transcodeRealtimeFactor);
        return Results.Ok(await mediator.Send(new GetAudioCostEstimateQuery(scenario), ct));
    }

    private static async Task<IResult> GetMetering(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAudioCostMeteringQuery(), ct));

    private static async Task<IResult> GetStatus(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetAudioCostStatusQuery(), ct));
}
