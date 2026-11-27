using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SynthCrate.Infrastructure.Hubs;

/// <summary>
/// The template's schedule-update hub. No schedule events remain since P1; the risk-areas run sets the new event
/// vocabulary. Every connection joins its own user's group on connect, the same way NotificationHub does. The
/// template's JoinStudio (checked against the tenant_id claim) went with tenancy (P2).
/// </summary>
[Authorize]
public class ScheduleHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        string? userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userId, out Guid uid))
            await Groups.AddToGroupAsync(Context.ConnectionId, NotificationHub.UserGroup(uid));

        await base.OnConnectedAsync();
    }
}
