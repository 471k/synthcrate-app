using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Notifications.Queries;

public record GetNotificationsQuery(
    Guid? RecipientId,
    string? Channel,
    DateTime? From,
    DateTime? To) : IRequest<List<NotificationLogResponse>>;

public class GetNotificationsHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetNotificationsQuery, List<NotificationLogResponse>>
{
    public async Task<List<NotificationLogResponse>> Handle(
        GetNotificationsQuery query, CancellationToken ct)
    {
        IQueryable<NotificationLog> q = await NotificationReadRule.VisibleAsync(db, currentUser, ct);

        // The recipient filter is the admin's only (the template's studio owner used it; that branch is gone).
        // A creator's read ignores it and always returns their own rows.
        if (currentUser.Role == "admin" && query.RecipientId.HasValue)
            q = q.Where(n => n.RecipientId == query.RecipientId.Value);

        if (query.Channel is not null)
            q = q.Where(n => n.Channel.ToString() == query.Channel);

        if (query.From.HasValue)
            q = q.Where(n => n.SentAt >= query.From.Value);

        if (query.To.HasValue)
            q = q.Where(n => n.SentAt <= query.To.Value);

        List<NotificationLog> logs = await q
            .OrderByDescending(n => n.SentAt)
            .ToListAsync(ct);

        Dictionary<Guid, string> names = await ResolveRecipientNamesAsync(logs, ct);

        return logs
            .Select(n => Map(n, n.RecipientId.HasValue ? names.GetValueOrDefault(n.RecipientId.Value) : null))
            .ToList();
    }

    // RecipientId is polymorphic (a Studio.Id or an Artist.Id, per RecipientType) — batch-resolve
    // them rather than N+1-ing per row. A missing lookup leaves the name out of the dictionary;
    // callers fall back to showing the raw id.
    private async Task<Dictionary<Guid, string>> ResolveRecipientNamesAsync(
        List<NotificationLog> logs, CancellationToken ct)
    {
        // Admin rows carry a studio's Id too (see NotificationRecipientType.Admin) — same
        // shape as the Studio case, resolved via the same single db.Studios query below.
        List<Guid> studioIds = logs
            .Where(n => (n.RecipientType == NotificationRecipientType.Studio
                      || n.RecipientType == NotificationRecipientType.Admin) && n.RecipientId.HasValue)
            .Select(n => n.RecipientId!.Value)
            .Distinct()
            .ToList();

        List<Guid> artistIds = logs
            .Where(n => n.RecipientType == NotificationRecipientType.Artist && n.RecipientId.HasValue)
            .Select(n => n.RecipientId!.Value)
            .Distinct()
            .ToList();

        Dictionary<Guid, string> names = [];

        if (studioIds.Count > 0)
        {
            List<(Guid Id, string Name)> studios = await db.Studios
                .AsNoTracking()
                .Where(s => studioIds.Contains(s.Id))
                .Select(s => new ValueTuple<Guid, string>(s.Id, s.Name))
                .ToListAsync(ct);

            foreach ((Guid id, string name) in studios)
                names[id] = name;
        }

        if (artistIds.Count > 0)
        {
            List<(Guid Id, string Name)> artists = await db.Artists
                .AsNoTracking()
                .Where(a => artistIds.Contains(a.Id))
                .Select(a => new ValueTuple<Guid, string>(a.Id, a.FirstName + " " + a.LastName))
                .ToListAsync(ct);

            foreach ((Guid id, string name) in artists)
                names[id] = name;
        }

        return names;
    }

    internal static NotificationLogResponse Map(NotificationLog n, string? recipientName = null) => new(
        n.Id, n.RecipientId, recipientName, n.Channel.ToString(),
        n.Subject, n.Body, n.SentAt, n.IsSuccess, n.CreatedAt);
}

/// <summary>
/// Which notification rows a caller may read: the admin reads platform notices (RecipientType.Admin), a creator the
/// rows addressed to their own Artist row, everyone else none. The list (GET /notifications) and the email preview
/// (D21, PD48) both start from it, so a preview is never readable when the row isn't in the caller's list.
/// </summary>
public static class NotificationReadRule
{
    public static async Task<IQueryable<NotificationLog>> VisibleAsync(IAppDbContext db, ICurrentUser currentUser, CancellationToken ct)
    {
        if (currentUser.Role == "admin")
        {
            // IgnoreQueryFilters() is kept (extraction 2.1 item 6, approved-usages row); it drops the soft-delete
            // filter, so DeletedAt == null is reapplied explicitly.
            return db.NotificationLogs.IgnoreQueryFilters().AsNoTracking()
                .Where(n => n.DeletedAt == null && n.RecipientType == NotificationRecipientType.Admin);
        }

        IQueryable<NotificationLog> q = db.NotificationLogs.AsNoTracking();

        if (currentUser.Role == "creator")
        {
            // A creator only ever sees notifications addressed to their own Artist row.
            Guid? myArtistId = await db.Artists
                .Where(a => a.UserId == currentUser.UserId)
                .Select(a => (Guid?)a.Id)
                .FirstOrDefaultAsync(ct);

            return q.Where(n => n.RecipientType == NotificationRecipientType.Artist
                             && n.RecipientId == myArtistId);
        }

        // Everyone else sees none. In the template a studio owner saw the whole log of their studio, scoped by the
        // tenant filter; with that filter gone (P2) the same branch would have returned every row in the table.
        // Listener-addressed notifications were keyed to the per-studio Client row, removed in P1.
        return q.Where(n => false);
    }
}

public class GetNotificationsValidator : AbstractValidator<GetNotificationsQuery>
{
    public GetNotificationsValidator()
    {
        RuleFor(x => x.Channel)
            .Must(c => c is null or "Email" or "Sms" or "InApp")
            .WithMessage("Channel must be 'Email', 'Sms', or 'InApp'.");

        RuleFor(x => x)
            .Must(x => x.From is null || x.To is null || x.From <= x.To)
            .WithMessage("'from' must be before or equal to 'to'.")
            .OverridePropertyName("From");
    }
}
