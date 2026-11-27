using MediatR;
using SynthCrate.Application.ConductReports.Commands;
using SynthCrate.Application.ConductReports.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;

namespace SynthCrate.API.Endpoints;

public static class ConductReportEndpoints
{
    public static void MapConductReportEndpoints(this IEndpointRouteBuilder app)
    {

        app.MapGet("/api/v1/artists/me/conduct-reports", GetMyConductReportsAsArtist)
           .RequireAuthorization("CreatorAndAbove");

        // Gated LabelManagerOnly at the route level (which includes admin). Inside the handler only the admin can
        // read or resolve a report (ConductReportAuthorizationGuard): a label manager gets 404, since studios and
        // the owner's report inbox went with tenancy (P2).
        app.MapPatch("/api/v1/conduct-reports/{id:guid}/status", UpdateConductReportStatus)
           .RequireAuthorization("LabelManagerOnly");

        RouteGroupBuilder platform = app.MapGroup("/api/v1/platform/conduct-reports")
            .RequireAuthorization("AdminOnly");
        platform.MapGet("", GetConductReports);
    }

    private static async Task<IResult> GetMyConductReportsAsArtist(ISender mediator, CancellationToken ct)
    {
        List<ConductReportResponse> result =
            await mediator.Send(new GetMyConductReportsAsArtistQuery(), ct);
        return Results.Ok(result);
    }

    private static bool TryParseReportStatus(string raw, out ReportStatus status) =>
        Enum.TryParse(raw, ignoreCase: true, out status) && Enum.IsDefined(status);

    private static async Task<IResult> UpdateConductReportStatus(
        Guid id, UpdateConductReportStatusRequest request, ISender mediator, CancellationToken ct)
    {
        if (!TryParseReportStatus(request.Status, out ReportStatus status))
            return Results.BadRequest("Unrecognized status.");

        await mediator.Send(
            new UpdateConductReportStatusCommand(id, status, request.ResolutionNote), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetConductReports(
        ISender mediator, CancellationToken ct,
        string? category = null, string? status = null, Guid? artistId = null)
    {
        List<ConductReportResponse> result =
            await mediator.Send(new GetConductReportsQuery(category, status, artistId), ct);
        return Results.Ok(result);
    }
}
