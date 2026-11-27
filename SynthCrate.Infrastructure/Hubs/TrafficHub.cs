using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Hubs;

/// <summary>
/// Unlike ScheduleHub/NotificationHub (a per-user group joined on connect), this hub has exactly one group,
/// "platform:traffic", because every client able to connect at all is already admin-scoped by the [Authorize]
/// policy below. No client-supplied id ever picks a group.
/// </summary>
[Authorize(Policy = "AdminOnly")]
public class TrafficHub(ITrafficConnectionCounter connectionCounter) : Hub
{
    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, "platform:traffic");
        connectionCounter.Increment();
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        connectionCounter.Decrement();
        await base.OnDisconnectedAsync(exception);
    }
}
