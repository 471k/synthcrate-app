using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Notifications.Queries;

/// <summary>
/// D21 (PD48 (a)): the stored HTML of one email notification, served by the API as its own document with a narrow
/// policy, so the preview doesn't inherit the app's Content-Security-Policy. Readable exactly when the row is in the
/// caller's list (<see cref="NotificationReadRule"/>); anything else, a missing row and a non-email row included,
/// is 404.
/// </summary>
public record GetNotificationPreviewQuery(Guid Id) : IRequest<string>;

public class GetNotificationPreviewHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetNotificationPreviewQuery, string>
{
    public async Task<string> Handle(GetNotificationPreviewQuery query, CancellationToken ct)
    {
        IQueryable<NotificationLog> visible = await NotificationReadRule.VisibleAsync(db, currentUser, ct);

        string? body = await visible
            .Where(n => n.Id == query.Id && n.Channel == NotificationChannel.Email)
            .Select(n => n.Body)
            .FirstOrDefaultAsync(ct);

        return body ?? throw new NotFoundException(nameof(NotificationLog), query.Id);
    }
}

public class GetNotificationPreviewValidator : AbstractValidator<GetNotificationPreviewQuery>
{
    public GetNotificationPreviewValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
