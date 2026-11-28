using Microsoft.AspNetCore.SignalR;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Hubs;

namespace SynthCrate.Infrastructure.Services;

public class RealtimeNotifier(
    IHubContext<ScheduleHub> scheduleHub,
    IHubContext<NotificationHub> notificationHub,
    IHubContext<SupportHub> supportHub) : IRealtimeNotifier
{
    public async Task NotifyStudioAsync(Guid studioId, string eventName, object payload, CancellationToken ct)
    {
        string group = $"studio:{studioId}";
        IClientProxy target = eventName switch
        {
            "NotificationReceived" => notificationHub.Clients.Group(group),
            _ => scheduleHub.Clients.Group(group)
        };
        await target.SendAsync(eventName, payload, ct);
    }

    public async Task NotifyTicketAsync(Guid feedbackReportId, string eventName, object payload, CancellationToken ct) =>
        await supportHub.Clients.Group($"ticket:{feedbackReportId}").SendAsync(eventName, payload, ct);

    public async Task NotifyAdminsAsync(string eventName, object payload, CancellationToken ct) =>
        await notificationHub.Clients.Group("platform:admin-notifications").SendAsync(eventName, payload, ct);

    public async Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct) =>
        await notificationHub.Clients.Group(NotificationHub.UserGroup(userId)).SendAsync(eventName, payload, ct);
}
