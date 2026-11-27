using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SynthCrate.Infrastructure.Hubs;

/// <summary>
/// In-app notification push. Every connection joins its own user's group ("user:{userId}"), and an admin connection
/// also joins "platform:admin-notifications". Claims are read from Context.User (ICurrentUser is not populated for hub
/// invocations).
///
/// The template had a JoinStudio method that checked the caller's tenant_id claim against the requested studio;
/// SynthCrate issues no tenant claim (P2), so studio groups are gone. Groups are joined here on connect, never by a
/// client-supplied id, so nobody can join another user's group. No OnDisconnectedAsync override is needed: SignalR
/// removes a disconnected connection from all of its groups.
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        string? userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userId, out Guid uid))
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(uid));

        string role = Context.User?.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            await Groups.AddToGroupAsync(Context.ConnectionId, "platform:admin-notifications");

        await base.OnConnectedAsync();
    }

    public static string UserGroup(Guid userId) => $"user:{userId}";
}
