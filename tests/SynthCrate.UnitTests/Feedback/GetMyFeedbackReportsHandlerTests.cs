using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Feedback.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Feedback;

public class GetMyFeedbackReportsHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public GetMyFeedbackReportsHandlerTests()
    {
        _user.UserId.Returns(_userId);
    }

    private GetMyFeedbackReportsHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_ReturnsOnlyReportsSubmittedByCurrentUser()
    {
        AddReport(_userId, "listener", FeedbackType.SupportRequest);
        AddReport(_userId, "listener", FeedbackType.BugReport);
        AddReport(Guid.NewGuid(), "listener", FeedbackType.SupportRequest); // other user
        await _db.SaveChangesAsync();

        List<MyFeedbackReportResponse> result = await CreateSut().Handle(new GetMyFeedbackReportsQuery(), default);

        // The template also scoped this to the caller's current studio; with no studios (P2) every report of theirs shows.
        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task Handle_FiltersByType_WhenProvided()
    {
        AddReport(_userId, "creator", FeedbackType.SupportRequest);
        AddReport(_userId, "creator", FeedbackType.BugReport);
        await _db.SaveChangesAsync();

        List<MyFeedbackReportResponse> result =
            await CreateSut().Handle(new GetMyFeedbackReportsQuery("SupportRequest"), default);

        result.Should().ContainSingle();
        result[0].Type.Should().Be("SupportRequest");
    }

    [Fact]
    public async Task Handle_NoMatchingReports_ReturnsEmptyList()
    {
        List<MyFeedbackReportResponse> result = await CreateSut().Handle(new GetMyFeedbackReportsQuery(), default);
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ReportWithAdminNote_ResponseCarriesNoNote()
    {
        FeedbackReport report = FeedbackReport.Create(_userId, "listener", FeedbackType.SupportRequest, "Title", "Body of the report.");
        report.UpdateStatus(FeedbackStatus.Reviewing, "internal: suspect this user is a reseller");
        _db.FeedbackReports.Add(report);
        await _db.SaveChangesAsync();

        List<MyFeedbackReportResponse> result = await CreateSut().Handle(new GetMyFeedbackReportsQuery(), default);

        result.Should().ContainSingle();
        typeof(MyFeedbackReportResponse).GetProperty("AdminNote").Should().BeNull(
            "the submitter's type must not have the field at all, not merely leave it null");
        System.Text.Json.JsonSerializer.Serialize(result).Should().NotContain("reseller");
    }

    private void AddReport(Guid submitterUserId, string role, FeedbackType type) =>
        _db.FeedbackReports.Add(FeedbackReport.Create(submitterUserId, role, type, "Title", "Body of the report."));
}
