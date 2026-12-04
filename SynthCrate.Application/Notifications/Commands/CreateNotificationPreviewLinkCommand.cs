using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Notifications.Queries;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Notifications.Commands;

/// <summary>
/// D32 (PD49, EP1): a short-lived, single-use link to one email's preview, for the app's preview frame (an iframe
/// can't send the Bearer header). Same visibility as the preview itself (<see cref="NotificationReadRule"/>): a row
/// the caller can't read, a missing row and a non-email row are all 404. Without a signing key the feature is off: 503.
/// </summary>
public record CreateNotificationPreviewLinkCommand(Guid Id) : IRequest<NotificationPreviewLinkResponse>;

public class CreateNotificationPreviewLinkHandler(
    IAppDbContext db, ICurrentUser currentUser, IOptions<NotificationPreviewOptions> options, TimeProvider clock)
    : IRequestHandler<CreateNotificationPreviewLinkCommand, NotificationPreviewLinkResponse>
{
    public const string NotConfiguredMessage = "Email previews aren't available right now.";

    public async Task<NotificationPreviewLinkResponse> Handle(CreateNotificationPreviewLinkCommand command, CancellationToken ct)
    {
        byte[] key = options.Value.KeyBytes() ?? throw new ServiceUnavailableException(NotConfiguredMessage);

        IQueryable<NotificationLog> visible = await NotificationReadRule.VisibleAsync(db, currentUser, ct);
        bool exists = await visible.AnyAsync(n => n.Id == command.Id && n.Channel == NotificationChannel.Email, ct);
        if (!exists) throw new NotFoundException(nameof(NotificationLog), command.Id);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        string token = NotificationPreviewTokens.Issue(
            new NotificationPreviewTokenClaims(command.Id, currentUser.UserId, now, Guid.NewGuid()), key);
        return new NotificationPreviewLinkResponse(
            $"/api/v1/notifications/{command.Id}/preview?t={Uri.EscapeDataString(token)}",
            now.Add(NotificationPreviewTokens.Ttl));
    }
}

public class CreateNotificationPreviewLinkValidator : AbstractValidator<CreateNotificationPreviewLinkCommand>
{
    public CreateNotificationPreviewLinkValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
