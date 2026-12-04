using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Notifications.Queries;

/// <summary>
/// D21 (PD48 (a)): the stored HTML of one email notification, served by the API as its own document with a narrow
/// policy, so the preview doesn't inherit the app's Content-Security-Policy.
/// <para>
/// Signed in (the Bearer header): readable exactly when the row is in the caller's list
/// (<see cref="NotificationReadRule"/>); anything else, a missing row and a non-email row included, is 404.
/// </para>
/// <para>
/// D32 (PD49, EP3): signed out with a <paramref name="Token"/> from <c>POST …/preview-link</c>: the token must be
/// valid, unexpired, for this notification and unused (Redis <c>SET NX</c>); the row must still exist and be an email.
/// Visibility was checked when the link was issued, at most 60 seconds earlier. A rejected token gives
/// <see cref="NotificationPreview.Rejected"/> (401 with no detail).
/// </para>
/// </summary>
public record GetNotificationPreviewQuery(Guid Id, string? Token = null) : IRequest<NotificationPreview>;

/// <summary>The preview's HTML, or <see cref="Rejected"/> when a preview link was refused.</summary>
public record NotificationPreview(string? Html)
{
    public static readonly NotificationPreview Rejected = new((string?)null);

    public bool IsRejected => Html is null;
}

public class GetNotificationPreviewHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IOptions<NotificationPreviewOptions> options,
    INotificationPreviewReplayStore replayStore,
    TimeProvider clock)
    : IRequestHandler<GetNotificationPreviewQuery, NotificationPreview>
{
    public async Task<NotificationPreview> Handle(GetNotificationPreviewQuery query, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return await ByLinkAsync(query, ct);

        IQueryable<NotificationLog> visible = await NotificationReadRule.VisibleAsync(db, currentUser, ct);

        string? body = await visible
            .Where(n => n.Id == query.Id && n.Channel == NotificationChannel.Email)
            .Select(n => n.Body)
            .FirstOrDefaultAsync(ct);

        return new NotificationPreview(body ?? throw new NotFoundException(nameof(NotificationLog), query.Id));
    }

    private async Task<NotificationPreview> ByLinkAsync(GetNotificationPreviewQuery query, CancellationToken ct)
    {
        byte[]? key = options.Value.KeyBytes();
        if (key is null || query.Token is null) return NotificationPreview.Rejected;

        NotificationPreviewTokenClaims? claims = NotificationPreviewTokens.Verify(query.Token, key, clock.GetUtcNow().UtcDateTime);
        if (claims is null || claims.NotificationId != query.Id) return NotificationPreview.Rejected;
        if (!await replayStore.TryConsumeAsync(claims.TokenId, NotificationPreviewTokens.Ttl, ct)) return NotificationPreview.Rejected;

        string? body = await db.NotificationLogs.AsNoTracking()
            .Where(n => n.Id == query.Id && n.Channel == NotificationChannel.Email)
            .Select(n => n.Body)
            .FirstOrDefaultAsync(ct);

        return new NotificationPreview(body ?? throw new NotFoundException(nameof(NotificationLog), query.Id));
    }
}

public class GetNotificationPreviewValidator : AbstractValidator<GetNotificationPreviewQuery>
{
    public GetNotificationPreviewValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
