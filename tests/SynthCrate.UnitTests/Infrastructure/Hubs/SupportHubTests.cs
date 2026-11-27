using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Hubs;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Infrastructure.Hubs;

/// <summary>
/// A support ticket is a private conversation: JoinTicket adds only the submitter or an admin to the ticket's group.
/// The template also compared the caller's tenant claim; SynthCrate issues none (P2), so ownership is the submitter's
/// user id alone.
/// </summary>
public class SupportHubTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private async Task<FeedbackReport> SeedTicket(Guid submitterUserId)
    {
        FeedbackReport report = FeedbackReport.Create(submitterUserId, "listener", FeedbackType.SupportRequest, "Help", "Something broke.");
        _db.FeedbackReports.Add(report);
        await _db.SaveChangesAsync();
        return report;
    }

    private SupportHub Hub(Guid? userId, string role, IGroupManager groups) =>
        new(_db) { Context = FakeHubCallerContext.Build("conn-1", userId, role), Groups = groups };

    [Fact]
    public async Task JoinTicket_Submitter_JoinsTheTicketGroup()
    {
        Guid userId = Guid.NewGuid();
        FeedbackReport ticket = await SeedTicket(userId);
        IGroupManager groups = Substitute.For<IGroupManager>();

        await Hub(userId, "listener", groups).JoinTicket(ticket.Id.ToString());

        await groups.Received(1).AddToGroupAsync("conn-1", $"ticket:{ticket.Id}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinTicket_Admin_JoinsAnyTicketGroup()
    {
        FeedbackReport ticket = await SeedTicket(Guid.NewGuid());
        IGroupManager groups = Substitute.For<IGroupManager>();

        await Hub(Guid.NewGuid(), "admin", groups).JoinTicket(ticket.Id.ToString());

        await groups.Received(1).AddToGroupAsync("conn-1", $"ticket:{ticket.Id}", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("listener")]
    [InlineData("creator")]
    [InlineData("label_manager")]
    public async Task JoinTicket_SomeoneElse_IsNotAdded(string role)
    {
        FeedbackReport ticket = await SeedTicket(Guid.NewGuid());
        IGroupManager groups = Substitute.For<IGroupManager>();

        await Hub(Guid.NewGuid(), role, groups).JoinTicket(ticket.Id.ToString());

        await groups.DidNotReceive().AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinTicket_NoUserIdClaim_IsNotAdded()
    {
        FeedbackReport ticket = await SeedTicket(Guid.NewGuid());
        IGroupManager groups = Substitute.For<IGroupManager>();

        await Hub(null, "listener", groups).JoinTicket(ticket.Id.ToString());

        await groups.DidNotReceive().AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
