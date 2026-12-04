using MediatR;
using Microsoft.AspNetCore.Authorization;
using SynthCrate.Application.Notifications.Commands;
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
        // D32 (PD49, EP3): anonymous at the routing level because the app's preview frame can't send the Bearer
        // header; PreviewAccess makes the decision (architecture.md "AllowAnonymous Exceptions"). With the header the
        // rule is today's (ListenerAndAbove, then NotificationReadRule); without it, only a valid single-use link.
        group.MapGet("/{id:guid}/preview", GetNotificationPreview).AllowAnonymous().AddEndpointFilter(PreviewAccess);
        group.MapPost("/{id:guid}/preview-link", CreateNotificationPreviewLink)
            .RequireAuthorization("ListenerAndAbove")
            .RequireRateLimiting("preview-link");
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

    /// <summary>
    /// The preview's authorization (EP3). Signed in: the <c>ListenerAndAbove</c> policy, exactly as before the link
    /// existed (403 when it fails). Signed out: a request with no link is challenged (401) before anything runs; one
    /// with a link goes to the handler, which verifies it.
    /// </summary>
    private static async ValueTask<object?> PreviewAccess(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        HttpContext http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated == true)
        {
            IAuthorizationService authorization = http.RequestServices.GetRequiredService<IAuthorizationService>();
            AuthorizationResult result = await authorization.AuthorizeAsync(http.User, "ListenerAndAbove");
            if (!result.Succeeded) return Results.Forbid();
        }
        else if (string.IsNullOrEmpty(http.Request.Query["t"]))
        {
            return Results.Challenge();
        }

        return await next(context);
    }

    private static async Task<IResult> GetNotificationPreview(Guid id, string? t, ISender mediator, HttpContext http, CancellationToken ct)
    {
        NotificationPreview preview = await mediator.Send(new GetNotificationPreviewQuery(id, t), ct);
        if (preview.IsRejected) return Results.Challenge();

        http.Response.Headers.ContentSecurityPolicy = PreviewContentSecurityPolicy;
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = "no-store";
        // EP4: remote images in an email must never receive this URL (it can carry a link token).
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Content(preview.Html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> CreateNotificationPreviewLink(Guid id, ISender mediator, CancellationToken ct)
    {
        NotificationPreviewLinkResponse link = await mediator.Send(new CreateNotificationPreviewLinkCommand(id), ct);
        return Results.Ok(link);
    }

}
