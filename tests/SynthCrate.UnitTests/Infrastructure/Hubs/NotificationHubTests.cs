using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using SynthCrate.Infrastructure.Hubs;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Infrastructure.Hubs;

/// <summary>
/// Every connection joins its own user's group on connect, an admin also the platform group. The template's
/// JoinStudio (checked against the tenant_id claim) went with tenancy (P2); there is no method a client can call to
/// join any group, so nobody can join another user's group.
/// </summary>
public class NotificationHubTests
{
    [Fact]
    public async Task OnConnectedAsync_JoinsTheCallersOwnUserGroup()
    {
        Guid userId = Guid.NewGuid();
        IGroupManager groups = Substitute.For<IGroupManager>();
        NotificationHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", userId, "listener"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.Received(1).AddToGroupAsync("conn-1", $"user:{userId}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnConnectedAsync_NoUserIdClaim_JoinsNoUserGroup()
    {
        IGroupManager groups = Substitute.For<IGroupManager>();
        NotificationHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", userId: null, role: "listener"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.DidNotReceive().AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnConnectedAsync_AdminRole_JoinsPlatformAdminNotificationsGroup()
    {
        IGroupManager groups = Substitute.For<IGroupManager>();
        NotificationHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", Guid.NewGuid(), role: "admin"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.Received(1)
            .AddToGroupAsync("conn-1", "platform:admin-notifications", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnConnectedAsync_NonAdminRole_DoesNotJoinPlatformAdminNotificationsGroup()
    {
        IGroupManager groups = Substitute.For<IGroupManager>();
        NotificationHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", Guid.NewGuid(), "label_manager"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.DidNotReceive()
            .AddToGroupAsync(Arg.Any<string>(), "platform:admin-notifications", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Hub_ExposesNoClientCallableGroupJoin()
    {
        // The template's JoinStudio/LeaveStudio are gone: a client-supplied id must never pick a group.
        typeof(NotificationHub).GetMethods()
            .Where(m => m.DeclaringType == typeof(NotificationHub) && !m.IsStatic && m.Name != nameof(Hub.OnConnectedAsync))
            .Should().BeEmpty();
    }
}
