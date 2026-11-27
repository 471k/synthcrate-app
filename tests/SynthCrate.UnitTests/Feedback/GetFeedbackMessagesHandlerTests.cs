using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Feedback.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Feedback;

public class GetFeedbackMessagesHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _ownerUserId = Guid.NewGuid();

    private GetFeedbackMessagesHandler CreateSut() => new(_db, _user);

    private FeedbackReport SeedReport(Guid submitterUserId)
    {
        FeedbackReport report = FeedbackReport.Create(submitterUserId, "label_manager", FeedbackType.SupportRequest, "Title", "Body of the ticket.");
        _db.FeedbackReports.Add(report);
        return report;
    }

    [Fact]
    public async Task Handle_TicketOwner_CanReadMessages()
    {
        FeedbackReport report = SeedReport(_ownerUserId);
        _db.FeedbackMessages.Add(FeedbackMessage.Create(report.Id, _ownerUserId, "label_manager", "Hello"));
        await _db.SaveChangesAsync();

        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        List<FeedbackMessageResponse> result = await CreateSut().Handle(new GetFeedbackMessagesQuery(report.Id), default);

        result.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_Admin_CanReadAnyTicketMessages()
    {
        FeedbackReport report = SeedReport(_ownerUserId);
        _db.FeedbackMessages.Add(FeedbackMessage.Create(report.Id, _ownerUserId, "label_manager", "Hello"));
        await _db.SaveChangesAsync();

        _user.UserId.Returns(Guid.NewGuid());
        _user.Role.Returns("admin");

        List<FeedbackMessageResponse> result = await CreateSut().Handle(new GetFeedbackMessagesQuery(report.Id), default);

        result.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_DifferentUser_ThrowsNotFound()
    {
        FeedbackReport report = SeedReport(_ownerUserId);
        await _db.SaveChangesAsync();

        _user.UserId.Returns(Guid.NewGuid()); // different user
        _user.Role.Returns("creator");

        Func<Task> act = () => CreateSut().Handle(new GetFeedbackMessagesQuery(report.Id), default);

        // 404, never 403: someone else's ticket answers like a missing one (OwnershipGuard's rule).
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_UnknownReportId_ThrowsNotFound()
    {
        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        Func<Task> act = () => CreateSut().Handle(new GetFeedbackMessagesQuery(Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_MessagesReturnedInChronologicalOrder()
    {
        FeedbackReport report = SeedReport(_ownerUserId);
        FeedbackMessage first = FeedbackMessage.Create(report.Id, _ownerUserId, "label_manager", "First");
        await Task.Delay(5);
        FeedbackMessage second = FeedbackMessage.Create(report.Id, _ownerUserId, "label_manager", "Second");
        _db.FeedbackMessages.Add(second);
        _db.FeedbackMessages.Add(first);
        await _db.SaveChangesAsync();

        _user.UserId.Returns(_ownerUserId);
        _user.Role.Returns("label_manager");

        List<FeedbackMessageResponse> result = await CreateSut().Handle(new GetFeedbackMessagesQuery(report.Id), default);

        result.Select(m => m.Body).Should().ContainInOrder("First", "Second");
    }
}
