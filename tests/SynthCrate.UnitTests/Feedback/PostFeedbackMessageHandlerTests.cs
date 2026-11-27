using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Feedback;

public class PostFeedbackMessageHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly IRealtimeNotifier _realtime = Substitute.For<IRealtimeNotifier>();
    private readonly Guid _ownerUserId = Guid.NewGuid();
    private readonly Guid _studioId = Guid.NewGuid();

    private PostFeedbackMessageHandler CreateSut() => new(_db, _user, _realtime);

    private FeedbackReport SeedReport(FeedbackStatus status = FeedbackStatus.Open)
    {
        FeedbackReport report = FeedbackReport.Create(_ownerUserId, "label_manager", FeedbackType.SupportRequest, "Title", "Body of the ticket.");
        if (status != FeedbackStatus.Open) report.UpdateStatus(status, null);
        _db.FeedbackReports.Add(report);
        return report;
    }

    [Fact]
    public async Task Handle_TicketOwner_CreatesMessage()
    {
        FeedbackReport report = SeedReport();
        await _db.SaveChangesAsync();
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        FeedbackMessageResponse result = await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Any update?")), default);

        result.Body.Should().Be("Any update?");
        _db.FeedbackMessages.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_TicketOwner_PushesSignalREventToTicketGroup()
    {
        FeedbackReport report = SeedReport();
        await _db.SaveChangesAsync();
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Any update?")), default);

        await _realtime.Received(1).NotifyTicketAsync(
            report.Id, "SupportMessageReceived", Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DifferentUser_ThrowsNotFound()
    {
        FeedbackReport report = SeedReport();
        await _db.SaveChangesAsync();
        _user.UserId.Returns(Guid.NewGuid());
        _user.Role.Returns("creator");

        Func<Task> act = () => CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Sneaky")), default);

        // 404, never 403: someone else's ticket answers like a missing one (OwnershipGuard's rule).
        await act.Should().ThrowAsync<NotFoundException>();
        _db.FeedbackMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_UnknownReportId_ThrowsNotFound()
    {
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        Func<Task> act = () => CreateSut().Handle(
            new PostFeedbackMessageCommand(Guid.NewGuid(), new PostFeedbackMessageRequest("Hi")), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_SubmitterReplyOnResolvedTicket_ReopensIt()
    {
        FeedbackReport report = SeedReport(FeedbackStatus.Resolved);
        await _db.SaveChangesAsync();
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Still broken")), default);

        report.Status.Should().Be(FeedbackStatus.Open);
        report.ResolvedAt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_SubmitterReplyOnDismissedTicket_ReopensIt()
    {
        FeedbackReport report = SeedReport(FeedbackStatus.Dismissed);
        await _db.SaveChangesAsync();
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Please reconsider")), default);

        report.Status.Should().Be(FeedbackStatus.Open);
    }

    [Fact]
    public async Task Handle_AdminReplyOnResolvedTicket_DoesNotReopenIt()
    {
        FeedbackReport report = SeedReport(FeedbackStatus.Resolved);
        await _db.SaveChangesAsync();
        _user.UserId.Returns(Guid.NewGuid());
        _user.Role.Returns("admin");

        await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Closing this out")), default);

        report.Status.Should().Be(FeedbackStatus.Resolved);
    }

    [Fact]
    public async Task Handle_ReplyOnOpenTicket_DoesNotChangeStatus()
    {
        FeedbackReport report = SeedReport(FeedbackStatus.Open);
        await _db.SaveChangesAsync();
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        await CreateSut().Handle(
            new PostFeedbackMessageCommand(report.Id, new PostFeedbackMessageRequest("Following up")), default);

        report.Status.Should().Be(FeedbackStatus.Open);
    }
}
