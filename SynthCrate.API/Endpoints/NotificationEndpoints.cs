using MediatR;
using SynthCrate.Application.Notifications.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/notifications")
            .RequireAuthorization();

        group.MapGet("/", GetNotifications).RequireAuthorization("ListenerAndAbove");
        group.MapGet("/{id:guid}/preview", GetNotificationPreview).RequireAuthorization("ListenerAndAbove");
    }

    /// <summary>
    /// D21 (PD48 (a)): the preview's own policy. Inline styles and remote or inline images are what email templates
    /// use; nothing else loads, nothing runs, no form posts, and only this origin may frame it.
    /// </summary>
    public const string PreviewContentSecurityPolicy =
        "default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'";

    private static async Task<IResult> GetNotifications(
        Guid? recipientId,
        string? channel,
        DateTime? from,
        DateTime? to,
        ISender mediator,
        CancellationToken ct)
    {
        List<NotificationLogResponse> result = await mediator.Send(
            new GetNotificationsQuery(recipientId, channel, from, to), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetNotificationPreview(Guid id, ISender mediator, HttpContext http, CancellationToken ct)
    {
        string html = await mediator.Send(new GetNotificationPreviewQuery(id), ct);
        http.Response.Headers.ContentSecurityPolicy = PreviewContentSecurityPolicy;
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = "no-store";
        return Results.Content(html, "text/html; charset=utf-8");
    }

}
