using System.Text.Json;
using FluentAssertions;
using SynthCrate.Application.Security.CspReports;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Security;

/// <summary>
/// D20 P2 (CSP5): the reduction rules for CSP violation reports and the validator.
/// Relative values parse as file:// URIs on Linux; every case here must hold on both OSes.
/// </summary>
public class CspReportReducerTests
{
    [Fact]
    public void DocumentPath_RelativeValue_IsCutAtQueryOnAnyOs() =>
        CspReportReducer.DocumentPath("/creator/tracks?x=1#f").Should().Be("/creator/tracks");

    [Fact]
    public void DocumentPath_NonWebScheme_FallsBackToRawValue()
    {
        string path = CspReportReducer.DocumentPath("file:///etc/passwd?x");

        path.Should().Be("file:///etc/passwd");
        path.Should().NotContain("?").And.NotContain("%");
    }

    [Fact]
    public void BlockedOrigin_RelativeValue_IsOther() =>
        CspReportReducer.BlockedOrigin("/static/x.js").Should().Be("other");

    [Fact]
    public void BlockedOrigin_FileUrl_IsFile() =>
        CspReportReducer.BlockedOrigin("file:///x").Should().Be("file");

    [Theory]
    [InlineData("https://cdn.example.com/img/a.png?sig=secret", "https://cdn.example.com")]
    [InlineData("https://cdn.example.com:8443/x", "https://cdn.example.com:8443")]
    [InlineData("wss://live.example.com/hubs", "wss://live.example.com")]
    [InlineData("inline", "inline")]
    [InlineData("eval", "eval")]
    [InlineData("data:image/png;base64,AAAA", "data")]
    [InlineData("blob:https://synthcrate.test/1234", "blob")]
    [InlineData("", "none")]
    [InlineData("chrome-extension://abc/script.js", "chrome-extension")]
    [InlineData("not a url", "other")]
    public void BlockedOrigin_KeepsSchemeAndHostOrTheKeyword(string blocked, string expected) =>
        CspReportReducer.BlockedOrigin(blocked).Should().Be(expected);

    [Theory]
    [InlineData("https://synthcrate.test/track/night-drive?utm_source=mail&email=a@b.c#top", "/track/night-drive")]
    [InlineData("https://synthcrate.test/", "/")]
    [InlineData("/creator/tracks?x=1", "/creator/tracks")]
    [InlineData(null, "/")]
    public void DocumentPath_DropsHostQueryAndFragment(string? document, string expected) =>
        CspReportReducer.DocumentPath(document).Should().Be(expected);

    [Fact]
    public void Legacy_ReportUriFormat_IsReduced()
    {
        const string body = """
            {"csp-report":{"document-uri":"https://synthcrate.test/discover?q=me","referrer":"https://google.com/?q=me",
            "violated-directive":"style-src-elem","effective-directive":"style-src-elem","original-policy":"default-src 'self'",
            "disposition":"report","blocked-uri":"inline","line-number":12,"source-file":"https://synthcrate.test/assets/x.js",
            "status-code":200,"script-sample":"color:red"}}
            """;

        CspReportReducer.Parse(CspReportContentTypes.Legacy, body).Should().Equal(
            new CspViolation("style-src-elem", "inline", "/discover", "report"));
    }

    [Fact]
    public void ReportingApiFormat_ReducesEveryCspViolation_AndSkipsOtherReportTypes()
    {
        const string body = """
            [{"type":"csp-violation","url":"https://synthcrate.test/release/x?a=1","user_agent":"Mozilla","age":10,
              "body":{"documentURL":"https://synthcrate.test/release/x?a=1","effectiveDirective":"img-src",
                      "blockedURL":"https://pub-123.r2.dev/images/a.jpg","disposition":"report","sample":"","lineNumber":3}},
             {"type":"deprecation","url":"https://synthcrate.test/","body":{"id":"x"}},
             {"type":"csp-violation","url":"https://synthcrate.test/","body":{"effectiveDirective":"script-src-elem",
                      "blockedURL":"eval","disposition":"enforce"}}]
            """;

        CspReportReducer.Parse(CspReportContentTypes.ReportingApi, body).Should().Equal(
            new CspViolation("img-src", "https://pub-123.r2.dev", "/release/x", "report"),
            new CspViolation("script-src-elem", "eval", "/", "enforce"));
    }

    [Fact]
    public void ControlCharactersAndLongValues_AreCleaned()
    {
        CspViolation v = CspReportReducer.Reduce("img-src\nINJECTED", "https://cdn.example.com", "/a\r\nb", "report");

        v.Directive.Should().Be("img-src");
        v.DocumentPath.Should().Be("/ab");
        CspReportReducer.DocumentPath("/" + new string('a', 500)).Length.Should().Be(200);
    }

    [Fact]
    public void MalformedJson_Throws() =>
        FluentActions.Invoking(() => CspReportReducer.Parse(CspReportContentTypes.Legacy, "{not json"))
            .Should().Throw<JsonException>();

    [Fact]
    public void WrongShapes_YieldNothing()
    {
        CspReportReducer.Parse(CspReportContentTypes.Legacy, "[1,2]").Should().BeEmpty();
        CspReportReducer.Parse(CspReportContentTypes.ReportingApi, """{"csp-report":{}}""").Should().BeEmpty();
    }

    [Theory]
    [InlineData("application/csp-report", true)]
    [InlineData("application/reports+json", true)]
    [InlineData("application/csp-report; charset=utf-8", true)]
    [InlineData("application/json", false)]
    [InlineData(null, false)]
    public void Validator_ContentType(string? contentType, bool valid)
    {
        RecordCspReportValidator sut = new();
        RecordCspReportCommand command = new(contentType, "{}");
        if (valid) sut.ShouldBeValid(command);
        else sut.ShouldFailOn(command, "ContentType");
    }

    [Fact]
    public void Validator_RefusesAnEmptyOrOversizedBody()
    {
        new RecordCspReportValidator().ShouldFailOn(new RecordCspReportCommand(CspReportContentTypes.Legacy, ""), "Body");
        new RecordCspReportValidator().ShouldFailOn(
            new RecordCspReportCommand(CspReportContentTypes.Legacy, new string('a', CspReportContentTypes.MaxBodyBytes + 1)), "Body");
    }
}
