using FluentAssertions;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Feedback;

public class UpdateFeedbackStatusHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private UpdateFeedbackStatusHandler CreateSut() => new(_db);

    [Fact]
    public async Task Handle_ValidRequest_UpdatesStatusAndAdminNote()
    {
        Guid id = await SeedReport();

        FeedbackReportResponse result = await CreateSut().Handle(
            new UpdateFeedbackStatusCommand(id, new UpdateFeedbackStatusRequest("Reviewing", "Looking into it")),
            default);

        result.Status.Should().Be("Reviewing");
        result.AdminNote.Should().Be("Looking into it");
        _db.FeedbackReports.Single(r => r.Id == id).Status.Should().Be(FeedbackStatus.Reviewing);
    }

    [Fact]
    public async Task Handle_ResolvingReport_SetsResolvedAt()
    {
        Guid id = await SeedReport();

        FeedbackReportResponse result = await CreateSut().Handle(
            new UpdateFeedbackStatusCommand(id, new UpdateFeedbackStatusRequest("Resolved", null)),
            default);

        result.ResolvedAt.Should().NotBeNull();
        result.ResolvedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Handle_ReopeningResolvedReport_ClearsResolvedAt()
    {
        Guid id = await SeedReport();
        await CreateSut().Handle(
            new UpdateFeedbackStatusCommand(id, new UpdateFeedbackStatusRequest("Resolved", null)), default);

        FeedbackReportResponse result = await CreateSut().Handle(
            new UpdateFeedbackStatusCommand(id, new UpdateFeedbackStatusRequest("Open", null)), default);

        result.ResolvedAt.Should().BeNull();
        _db.FeedbackReports.Single(r => r.Id == id).ResolvedAt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ReportNotFound_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new UpdateFeedbackStatusCommand(Guid.NewGuid(), new UpdateFeedbackStatusRequest("Reviewing", null)),
            default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private async Task<Guid> SeedReport()
    {
        FeedbackReport report = FeedbackReport.Create(
            submitterUserId: Guid.NewGuid(),
            submitterRole: "label_manager",
            type: FeedbackType.General,
            title: "Title",
            body: "Some feedback body here.");

        _db.FeedbackReports.Add(report);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return report.Id;
    }
}
