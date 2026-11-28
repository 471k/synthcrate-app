using MediatR;
using SynthCrate.Application.Moderation;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Reports, the moderation queue, decisions, appeals, flags and protected names (risk-areas P5), adapted in place from
/// the template's conduct-report endpoints. Filing a report is anonymous (architecture.md "AllowAnonymous
/// Exceptions": honeypot, `report-create` rate limit, length caps, one row). Admin routes live under
/// /api/v1/platform/moderation (AdminOnly; every write audited). Creators read their own notices and appeal
/// (CreatorAndAbove; another creator's decision is 404).
/// </summary>
public static class ModerationEndpoints
{
    public static void MapModerationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/reports", FileReport).AllowAnonymous().RequireRateLimiting("report-create");

        RouteGroupBuilder creator = app.MapGroup("/api/v1/creator/moderation").RequireAuthorization("CreatorAndAbove");
        creator.MapGet("", GetMyNotices);
        creator.MapPost("/{decisionId:guid}/appeal", SubmitAppeal);

        RouteGroupBuilder admin = app.MapGroup("/api/v1/platform/moderation").RequireAuthorization("AdminOnly");
        admin.MapGet("/reports", GetReports);
        admin.MapGet("/reports/{id:guid}", GetReport);
        admin.MapPost("/reports/{id:guid}/assign", AssignReport);
        admin.MapPost("/reports/{id:guid}/notes", AddNote);
        admin.MapPost("/reports/{id:guid}/decisions", DecideOnReport);
        admin.MapPost("/decisions", DecideDirectly);
        admin.MapGet("/flags", GetFlags);
        admin.MapPost("/flags/{id:guid}/resolve", ResolveFlag);
        admin.MapGet("/appeals", GetAppeals);
        admin.MapPost("/appeals/{id:guid}/decide", DecideAppeal);
        admin.MapGet("/protected-names", GetProtectedNames);
        admin.MapPost("/protected-names", AddProtectedName);
        admin.MapDelete("/protected-names/{id:guid}", RemoveProtectedName);

        RouteGroupBuilder creators = app.MapGroup("/api/v1/platform/creators").RequireAuthorization("AdminOnly");
        creators.MapGet("/{id:guid}/moderation", GetCreatorStatus);
        creators.MapPost("/{id:guid}/suspend", SuspendCreator);
        creators.MapPost("/{id:guid}/unsuspend", UnsuspendCreator);
    }

    private static async Task<IResult> FileReport(FileContentReportRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new FileContentReportCommand(request), ct);
        return Results.Accepted();
    }

    private static async Task<IResult> GetMyNotices(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetMyModerationNoticesQuery(), ct));

    private static async Task<IResult> SubmitAppeal(Guid decisionId, SubmitAppealRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new SubmitAppealCommand(decisionId, request.AppealText), ct));

    private static async Task<IResult> GetReports(
        ISender mediator, CancellationToken ct, string? status = null, string? reason = null, string? targetType = null,
        string? assignee = null, int page = 1, int pageSize = 25) =>
        Results.Ok(await mediator.Send(new GetReportsQuery(status, reason, targetType, assignee, page, pageSize), ct));

    private static async Task<IResult> GetReport(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetReportQuery(id), ct));

    private static async Task<IResult> AssignReport(Guid id, AssignReportRequest request, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new AssignReportCommand(id, request), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AddNote(Guid id, AddModerationNoteRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new AddModerationNoteCommand(id, request.Text), ct));

    private static async Task<IResult> DecideOnReport(Guid id, ModerationDecisionRequest request, ISender mediator, CancellationToken ct)
    {
        ModerationDecisionResponse decision = await mediator.Send(new DecideCommand(id, request), ct);
        return Results.Created($"/api/v1/platform/moderation/reports/{id}", decision);
    }

    private static async Task<IResult> DecideDirectly(ModerationDecisionRequest request, ISender mediator, CancellationToken ct)
    {
        ModerationDecisionResponse decision = await mediator.Send(new DecideCommand(null, request), ct);
        return Results.Created($"/api/v1/platform/moderation/decisions/{decision.Id}", decision);
    }

    private static async Task<IResult> GetFlags(ISender mediator, CancellationToken ct, string? status = null) =>
        Results.Ok(await mediator.Send(new GetModerationFlagsQuery(status), ct));

    private static async Task<IResult> ResolveFlag(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new ResolveFlagCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetAppeals(ISender mediator, CancellationToken ct, string? status = null) =>
        Results.Ok(await mediator.Send(new GetAppealsQuery(status), ct));

    private static async Task<IResult> DecideAppeal(Guid id, DecideAppealRequest request, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new DecideAppealCommand(id, request), ct));

    private static async Task<IResult> GetProtectedNames(ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetProtectedNamesQuery(), ct));

    private static async Task<IResult> AddProtectedName(AddProtectedNameRequest request, ISender mediator, CancellationToken ct)
    {
        ProtectedNameResponse name = await mediator.Send(new AddProtectedNameCommand(request.DisplayName), ct);
        return Results.Created($"/api/v1/platform/moderation/protected-names/{name.Id}", name);
    }

    private static async Task<IResult> RemoveProtectedName(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new RemoveProtectedNameCommand(id), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetCreatorStatus(Guid id, ISender mediator, CancellationToken ct) =>
        Results.Ok(await mediator.Send(new GetCreatorModerationStatusQuery(id), ct));

    private static async Task<IResult> SuspendCreator(Guid id, SuspendCreatorRequest request, ISender mediator, CancellationToken ct)
    {
        ModerationDecisionRequest decision = new("Suspend", request.GroundCode, request.FactsAndCircumstances, request.CountsAsStrike,
            null, "CreatorProfile", id);
        return Results.Ok(await mediator.Send(new DecideCommand(null, decision), ct));
    }

    private static async Task<IResult> UnsuspendCreator(Guid id, ISender mediator, CancellationToken ct)
    {
        await mediator.Send(new UnsuspendCreatorCommand(id), ct);
        return Results.NoContent();
    }
}
