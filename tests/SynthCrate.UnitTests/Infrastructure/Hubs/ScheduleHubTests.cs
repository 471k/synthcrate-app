using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using SynthCrate.Infrastructure.Hubs;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Infrastructure.Hubs;

/// <summary>
/// Same shape as NotificationHub: the caller joins their own user group on connect and there is no client-callable
/// join. The template's JoinStudio (checked against the tenant_id claim) went with tenancy (P2).
/// </summary>
public class ScheduleHubTests
{
    [Fact]
    public async Task OnConnectedAsync_JoinsTheCallersOwnUserGroup()
    {
        Guid userId = Guid.NewGuid();
        IGroupManager groups = Substitute.For<IGroupManager>();
        ScheduleHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", userId, "creator"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.Received(1).AddToGroupAsync("conn-1", $"user:{userId}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnConnectedAsync_NoUserIdClaim_JoinsNoGroup()
    {
        IGroupManager groups = Substitute.For<IGroupManager>();
        ScheduleHub hub = new()
        {
            Context = FakeHubCallerContext.Build("conn-1", userId: null, role: "admin"),
            Groups = groups,
        };

        await hub.OnConnectedAsync();

        await groups.DidNotReceive().AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Hub_ExposesNoClientCallableGroupJoin()
    {
        typeof(ScheduleHub).GetMethods()
            .Where(m => m.DeclaringType == typeof(ScheduleHub) && !m.IsStatic && m.Name != nameof(Hub.OnConnectedAsync))
            .Should().BeEmpty();
    }
}
