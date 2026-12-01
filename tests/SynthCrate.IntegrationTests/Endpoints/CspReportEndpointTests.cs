using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Security.CspReports;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D20 P2 (CSP5): <c>POST /api/v1/csp-reports</c>, anonymous, both report formats → 204; malformed JSON → 400; an
/// unsupported type → 422; over 16 KB → 413. The log event carries only the four reduced properties: no IP, user agent,
/// full URL or query string. The 429 is proven with the real rate limiter in <c>CspReportRateLimitingTests</c>.
/// </summary>
[Collection("Database")]
public class CspReportEndpointTests(DatabaseFixture fixture)
{
    /// <summary>Captures each log event's structured properties, not only its rendered text.</summary>
    private sealed class PropertyCapturingProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, string Message, IReadOnlyDictionary<string, object?> Properties)> Events { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
        public void Dispose() { }

        private sealed class Logger(PropertyCapturingProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Dictionary<string, object?> props = state is IEnumerable<KeyValuePair<string, object?>> kv
                    ? kv.ToDictionary(p => p.Key, p => p.Value) : [];
                owner.Events.Enqueue((category, formatter(state, exception), props));
            }
        }
    }

    private readonly PropertyCapturingProvider _logs = new();

    private Task<IHost> StartAsync() =>
        ApiTestHost.StartAsync(fixture, e => e.MapSecurityEndpoints(), services =>
            services.AddLogging(b => b.AddProvider(_logs)));

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string contentType, string body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/v1/csp-reports")
        {
            Content = new StringContent(body, Encoding.UTF8),
        };
        request.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Test)");
        return await client.SendAsync(request);
    }

    private List<IReadOnlyDictionary<string, object?>> Violations() => _logs.Events
        .Where(e => e.Category.EndsWith(nameof(RecordCspReportHandler), StringComparison.Ordinal) && e.Message.StartsWith("CSP violation", StringComparison.Ordinal))
        .Select(e => e.Properties).ToList();

    [Fact]
    public async Task ALegacyReport_Is204_AndLogsOnlyTheFourReducedFields()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        const string body = """
            {"csp-report":{"document-uri":"https://synthcrate.test/track/x?email=someone@example.com#top","referrer":"https://google.com/",
            "effective-directive":"img-src","blocked-uri":"https://pub-123.r2.dev/images/a.jpg?sig=secret","disposition":"report",
            "line-number":3,"source-file":"https://synthcrate.test/assets/app.js","script-sample":"secret sample"}}
            """;

        (await PostAsync(client, "application/csp-report", body)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        IReadOnlyDictionary<string, object?> props = Violations().Should().ContainSingle().Subject;
        props["Directive"].Should().Be("img-src");
        props["BlockedOrigin"].Should().Be("https://pub-123.r2.dev");
        props["DocumentPath"].Should().Be("/track/x");
        props["Disposition"].Should().Be("report");
        props.Keys.Where(k => k != "{OriginalFormat}").Should().BeEquivalentTo(["Directive", "BlockedOrigin", "DocumentPath", "Disposition"]);
        string everything = string.Join(" ", _logs.Events.Select(e => e.Message + " " + string.Join(" ", e.Properties.Values)));
        everything.Should().NotContain("203.0.113.7").And.NotContain("Mozilla").And.NotContain("email=")
            .And.NotContain("sig=secret").And.NotContain("secret sample").And.NotContain("someone@example.com");
    }

    [Fact]
    public async Task AReportingApiBatch_Is204_AndLogsEachCspViolation()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        const string body = """
            [{"type":"csp-violation","url":"https://synthcrate.test/","body":{"documentURL":"https://synthcrate.test/","effectiveDirective":"style-src-elem","blockedURL":"inline","disposition":"report"}},
             {"type":"csp-violation","url":"https://synthcrate.test/platform/traffic","body":{"documentURL":"https://synthcrate.test/platform/traffic","effectiveDirective":"img-src","blockedURL":"https://a.tile.openstreetmap.org/1/2/3.png","disposition":"report"}}]
            """;

        (await PostAsync(client, "application/reports+json", body)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Violations().Select(p => (p["Directive"], p["BlockedOrigin"], p["DocumentPath"])).Should().BeEquivalentTo(new[]
        {
            ((object?)"style-src-elem", (object?)"inline", (object?)"/"),
            ("img-src", "https://a.tile.openstreetmap.org", "/platform/traffic"),
        });
    }

    [Fact]
    public async Task MalformedJson_Is400_AndLogsNoViolation()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await PostAsync(client, "application/csp-report", "{not json")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Violations().Should().BeEmpty();
    }

    [Fact]
    public async Task AnUnsupportedType_Is422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await PostAsync(client, "text/plain", "{}")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task ABodyOver16KB_Is413()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string body = """{"csp-report":{"document-uri":"https://x/""" + new string('a', CspReportContentTypes.MaxBodyBytes) + "\"}}";

        (await PostAsync(client, "application/csp-report", body)).StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        Violations().Should().BeEmpty();
    }

    [Fact]
    public async Task TheRoute_IsAnonymous_WithTheCspReportRateLimit()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        RouteEndpoint endpoint = source.Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/api/v1/csp-reports");

        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("csp-report");
        endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().NotBeNull();
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Should().Equal("POST");
    }
}
