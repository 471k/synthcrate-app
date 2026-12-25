using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Feedback.Queries;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Application.Traffic.Commands;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Validators;

/// <summary>D68 phase F: the requests that had no validator.</summary>
public class D68ValidatorTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public void ConfirmEmail_NeedsAUserAndAToken()
    {
        ConfirmEmailValidator sut = new();
        sut.ShouldBeValid(new ConfirmEmailCommand(Id, "CfDJ8token"));
        sut.ShouldFailOn(new ConfirmEmailCommand(Guid.Empty, "CfDJ8token"), "UserId");
        sut.ShouldFailOn(new ConfirmEmailCommand(Id, ""), "Token");
        sut.ShouldFailOn(new ConfirmEmailCommand(Id, new string('a', 2001)), "Token");
    }

    [Fact]
    public void ConfirmChangeEmail_NeedsAUserAnAddressAndAToken()
    {
        ConfirmChangeEmailValidator sut = new();
        sut.ShouldBeValid(new ConfirmChangeEmailCommand(Id, "new@example.com", "CfDJ8token"));
        sut.ShouldFailOn(new ConfirmChangeEmailCommand(Guid.Empty, "new@example.com", "CfDJ8token"), "UserId");
        sut.ShouldFailOn(new ConfirmChangeEmailCommand(Id, "not an address", "CfDJ8token"), "NewEmail");
        sut.ShouldFailOn(new ConfirmChangeEmailCommand(Id, "new@example.com", ""), "Token");
    }

    [Fact]
    public void ResendVerification_NeedsAUser()
    {
        ResendVerificationEmailValidator sut = new();
        sut.ShouldBeValid(new ResendVerificationEmailCommand(Id));
        sut.ShouldFailOn(new ResendVerificationEmailCommand(Guid.Empty), "UserId");
    }

    private static RecordTrafficEventCommand Visit(Guid? visitor = null, string path = "/", string? browser = "Firefox", string? ipHash = null) =>
        new(visitor ?? Id, null, null, path, null, ipHash, "desktop", browser, "Windows");

    [Fact]
    public void RecordTrafficEvent_FitsItsColumns_AndLeavesALongPathToTheEntity()
    {
        RecordTrafficEventValidator sut = new();
        sut.ShouldBeValid(Visit());
        sut.ShouldBeValid(Visit(path: "/" + new string('a', 500)));
        sut.ShouldFailOn(Visit(visitor: Guid.Empty), "VisitorId");
        sut.ShouldFailOn(Visit(path: ""), "Path");
        sut.ShouldFailOn(Visit(browser: new string('b', 51)), "Browser");
        sut.ShouldFailOn(Visit(ipHash: new string('f', 65)), "IpHash");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("BugReport", "Open")]
    [InlineData("bugreport", "resolved")]
    public void GetFeedbackReports_TakesKnownFiltersOrNone(string? type, string? status) =>
        new GetFeedbackReportsValidator().ShouldBeValid(new GetFeedbackReportsQuery(type, status));

    [Fact]
    public void GetFeedbackReports_RefusesAFilterItDoesNotKnow()
    {
        new GetFeedbackReportsValidator().ShouldFailOn(new GetFeedbackReportsQuery("Praise"), "Type");
        new GetFeedbackReportsValidator().ShouldFailOn(new GetFeedbackReportsQuery(null, "Lost"), "Status");
    }

    [Fact]
    public void GetFeedbackMessages_NeedsAReport()
    {
        new GetFeedbackMessagesValidator().ShouldBeValid(new GetFeedbackMessagesQuery(Id));
        new GetFeedbackMessagesValidator().ShouldFailOn(new GetFeedbackMessagesQuery(Guid.Empty), "FeedbackReportId");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(90, true)]
    [InlineData(0, false)]
    [InlineData(91, false)]
    public void Traffic_Covers1To90Days(int days, bool valid)
    {
        if (valid)
        {
            new GetTrafficHistoryValidator().ShouldBeValid(new GetTrafficHistoryQuery(days));
            new GetTrafficBreakdownValidator().ShouldBeValid(new GetTrafficBreakdownQuery(days));
            return;
        }

        new GetTrafficHistoryValidator().ShouldFailOn(new GetTrafficHistoryQuery(days), "Days");
        new GetTrafficBreakdownValidator().ShouldFailOn(new GetTrafficBreakdownQuery(days), "Days");
    }
}
