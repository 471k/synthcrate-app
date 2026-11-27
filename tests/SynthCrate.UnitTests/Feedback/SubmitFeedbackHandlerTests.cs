using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Feedback;

public class SubmitFeedbackHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public SubmitFeedbackHandlerTests()
    {
        _user.UserId.Returns(_userId);
        _user.Role.Returns("creator");
    }

    private SubmitFeedbackHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_ValidRequest_CreatesAndPersistsReport()
    {
        SubmitFeedbackCommand command = Command("BugReport", "Broken button", "The submit button does nothing on Safari.");

        MyFeedbackReportResponse result = await CreateSut().Handle(command, default);

        FeedbackReport saved = _db.FeedbackReports.Single(r => r.Id == result.Id);
        saved.SubmitterUserId.Should().Be(_userId);
        saved.SubmitterRole.Should().Be("creator");
    }

    [Fact]
    public async Task Handle_ReturnsCorrectResponse()
    {
        SubmitFeedbackCommand command = Command("BugReport", "Broken button", "The submit button does nothing on Safari.");

        MyFeedbackReportResponse result = await CreateSut().Handle(command, default);

        result.Type.Should().Be("BugReport");
        result.Title.Should().Be("Broken button");
        result.Body.Should().Be("The submit button does nothing on Safari.");
        result.Status.Should().Be("Open");
        result.SubmitterRole.Should().Be("creator");
        result.ResolvedAt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_TitleAndBodyWithWhitespace_AreTrimmedBeforeStorage()
    {
        SubmitFeedbackCommand command = Command("General", "  Padded title  ", "  Padded body with enough characters.  ");

        MyFeedbackReportResponse result = await CreateSut().Handle(command, default);

        result.Title.Should().Be("Padded title");
        result.Body.Should().Be("Padded body with enough characters.");
    }

    [Fact]
    public async Task Handle_WithAttachmentUrls_PersistsAndReturnsThem()
    {
        SubmitFeedbackCommand baseCommand = Command("BugReport", "Broken button", "The submit button does nothing on Safari.");
        SubmitFeedbackCommand command = baseCommand with
        {
            Request = baseCommand.Request with { AttachmentUrls = ["https://cdn.example.com/1.png", "https://cdn.example.com/2.mp4"] },
        };

        MyFeedbackReportResponse result = await CreateSut().Handle(command, default);

        result.AttachmentUrls.Should().Equal("https://cdn.example.com/1.png", "https://cdn.example.com/2.mp4");
        FeedbackReport saved = _db.FeedbackReports.Single(r => r.Id == result.Id);
        saved.AttachmentUrls.Should().Equal("https://cdn.example.com/1.png", "https://cdn.example.com/2.mp4");
    }

    [Fact]
    public async Task Handle_WithoutAttachmentUrls_ReturnsEmptyList()
    {
        SubmitFeedbackCommand command = Command("BugReport", "Broken button", "The submit button does nothing on Safari.");

        MyFeedbackReportResponse result = await CreateSut().Handle(command, default);

        result.AttachmentUrls.Should().BeEmpty();
    }

    private static SubmitFeedbackCommand Command(string type, string title, string body) =>
        new(new SubmitFeedbackRequest(type, title, body));
}
