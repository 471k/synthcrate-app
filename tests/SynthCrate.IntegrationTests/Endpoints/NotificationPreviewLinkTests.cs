using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Middleware;
using SynthCrate.Application.Notifications;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>Single use for tests (production uses Redis <c>SET NX</c>, <c>RedisNotificationPreviewReplayStore</c>).</summary>
internal sealed class InMemoryNotificationPreviewReplayStore : INotificationPreviewReplayStore
{
    private readonly ConcurrentDictionary<Guid, byte> _seen = new();

    public Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct) => Task.FromResult(_seen.TryAdd(tokenId, 0));
}

/// <summary>
/// D32 (PD49, EP1–EP4, EP6): the app asks for a single-use link (POST …/preview-link) and loads the preview with it in
/// a frame that can't send the Bearer header. The link is bound to the notification and the user, lasts 60 seconds,
/// works once, and never shows up in a log line.
/// </summary>
[Collection("Database")]
public class NotificationPreviewLinkTests(DatabaseFixture fixture)
{
    private const string Html = "<html><body><p>Your track is live.</p><img src=\"https://cdn.example.test/logo.png\"></body></html>";

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private Task<IHost> StartAsync(
        string? key = null, TimeProvider? clock = null, Action<IServiceCollection>? more = null, Action<IApplicationBuilder>? pipeline = null) =>
        ApiTestHost.StartAsync(fixture, e => e.MapNotificationEndpoints(), services =>
        {
            services.AddSingleton(Options.Create(new NotificationPreviewOptions { LinkKey = key }));
            services.AddSingleton<INotificationPreviewReplayStore>(new InMemoryNotificationPreviewReplayStore());
            if (clock is not null) services.AddSingleton(clock);
            more?.Invoke(services);
        }, pipeline);

    private async Task<NotificationLog> SeedAsync(Guid? artistId, NotificationChannel channel = NotificationChannel.Email)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        NotificationLog log = new()
        {
            RecipientType = NotificationRecipientType.Artist,
            RecipientId = artistId,
            Channel = channel,
            Subject = "Seed",
            Body = Html,
            SentAt = DateTime.UtcNow,
            IsSuccess = true,
        };
        db.NotificationLogs.Add(log);
        await db.SaveChangesAsync();
        return log;
    }

    private async Task<(Guid UserId, NotificationLog Log)> OwnedEmailAsync()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        return (userId, await SeedAsync(artist.Id));
    }

    private static string LinkUrl(Guid id) => $"/api/v1/notifications/{id}/preview-link";

    private static async Task<NotificationPreviewLinkResponse> IssueAsync(HttpClient client, Guid id, Guid userId)
    {
        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(id), ApiTestHost.Token(userId, "creator"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<NotificationPreviewLinkResponse>())!;
    }

    private static string TokenOf(string url) => Uri.UnescapeDataString(url[(url.IndexOf("?t=", StringComparison.Ordinal) + 3)..]);

    // ── POST …/preview-link ─────────────────────────────────────────────────────

    [Fact]
    public async Task Owner_GetsALinkToThePreview_ValidFor60Seconds()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        MovableClock clock = new(DateTimeOffset.UtcNow);
        using IHost host = await StartAsync(NewKey(), clock);
        using HttpClient client = host.GetTestServer().CreateClient();

        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);

        link.Url.Should().StartWith($"/api/v1/notifications/{log.Id}/preview?t=");
        link.ExpiresAt.Should().Be(clock.GetUtcNow().UtcDateTime.AddSeconds(60));
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("listener")]
    [InlineData("admin")] // the admin reads platform notices only, not a creator's mail
    public async Task AnyoneButTheOwner_Gets404(string role)
    {
        (_, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(log.Id), ApiTestHost.Token(Guid.NewGuid(), role));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("?t=");
    }

    [Fact]
    public async Task ANonEmailRowAndAMissingRow_Get404()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        NotificationLog sms = await SeedAsync(artist.Id, NotificationChannel.Sms);
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(sms.Id), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(Guid.NewGuid()), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SignedOut_Gets401()
    {
        (_, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(log.Id), null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQta2V5")] // "short-key": decodes, but under 32 bytes
    public async Task WithoutAUsableKey_Is503_WithAPlainMessage(string? key)
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(key);
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(log.Id), ApiTestHost.Token(userId, "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be("Email previews aren't available right now.");
    }

    [Fact]
    public async Task EmptyId_IsRejectedByTheValidator()
    {
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinkUrl(Guid.Empty), ApiTestHost.Token(Guid.NewGuid(), "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task TheRoutes_CarryTheirPolicies_AndOnlyThePreviewIsAnonymous()
    {
        using IHost host = await StartAsync(NewKey());
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        RouteEndpoint Of(string pattern, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

        RouteEndpoint link = Of("/api/v1/notifications/{id:guid}/preview-link", "POST");
        link.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("preview-link");
        link.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Select(a => a.Policy).Should().Contain("ListenerAndAbove");
        link.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().BeNull();

        Of("/api/v1/notifications/{id:guid}/preview", "GET").Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().NotBeNull();
        Of("/api/v1/notifications/", "GET").Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Should().BeNull();
    }

    // ── GET …/preview?t= ────────────────────────────────────────────────────────

    [Fact]
    public async Task TheLink_LoadsThePreviewOnce_WithItsPolicyAndNoReferrer()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();
        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync()).Should().Be(Html);
        response.Headers.GetValues("Content-Security-Policy").Should().Equal(NotificationEndpoints.PreviewContentSecurityPolicy);
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");

        HttpResponseMessage again = await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null);
        again.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await again.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AnExpiredLink_Is401()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        MovableClock clock = new(DateTimeOffset.UtcNow);
        using IHost host = await StartAsync(NewKey(), clock);
        using HttpClient client = host.GetTestServer().CreateClient();
        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);

        clock.Advance(TimeSpan.FromSeconds(61));
        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("Your track is live");
    }

    [Fact]
    public async Task ALinkForAnotherNotification_Is401()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        (_, NotificationLog other) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();
        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);

        HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Get, $"/api/v1/notifications/{other.Id}/preview?t={Uri.EscapeDataString(TokenOf(link.Url))}", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("payload")]
    [InlineData("garbage")]
    public async Task ATamperedLink_Is401(string what)
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = TokenOf((await IssueAsync(client, log.Id, userId)).Url);
        string[] parts = token.Split('.');
        string tampered = what switch
        {
            "signature" => $"{parts[0]}.{(parts[1][0] == 'A' ? 'B' : 'A')}{parts[1][1..]}",
            "payload" => $"{(parts[0][0] == 'A' ? 'B' : 'A')}{parts[0][1..]}.{parts[1]}",
            _ => "not-a-token",
        };

        HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Get, $"/api/v1/notifications/{log.Id}/preview?t={Uri.EscapeDataString(tampered)}", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ALinkSignedWithAnotherKey_Is401()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        string url;
        using (IHost issuer = await StartAsync(NewKey()))
        {
            using HttpClient issuerClient = issuer.GetTestServer().CreateClient();
            url = (await IssueAsync(issuerClient, log.Id, userId)).Url;
        }

        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ALinkToARowDeletedSinceItWasIssued_Is404()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();
        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            await db.NotificationLogs.Where(n => n.Id == log.Id).ExecuteDeleteAsync();
        }

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task NoHeaderAndNoLink_Is401_AndAnEmptyLinkToo()
    {
        (_, NotificationLog log) = await OwnedEmailAsync();
        using IHost host = await StartAsync(NewKey());
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/notifications/{log.Id}/preview", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/notifications/{log.Id}/preview?t=", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task WithTheKeyRemovedAfterIssue_TheLinkIs401()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        string url;
        using (IHost issuer = await StartAsync(NewKey()))
        {
            using HttpClient issuerClient = issuer.GetTestServer().CreateClient();
            url = (await IssueAsync(issuerClient, log.Id, userId)).Url;
        }

        using IHost host = await StartAsync(key: null);
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── EP6: the token never reaches a log line ────────────────────────────────

    [Fact]
    public async Task NoLogLine_CarriesTheLinkToken_WithProductionLogLevels()
    {
        (Guid userId, NotificationLog log) = await OwnedEmailAsync();
        CapturingSink sink = new();
        LoggerConfiguration config = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink);
        // The API's own levels (appsettings.json Serilog:MinimumLevel:Override), so the test sees what production logs.
        IConfiguration appSettings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(FindRepoRoot(), "SynthCrate.API", "appsettings.json"))
            .Build();
        foreach (IConfigurationSection over in appSettings.GetSection("Serilog:MinimumLevel:Override").GetChildren())
            config = config.MinimumLevel.Override(over.Key, Enum.Parse<LogEventLevel>(over.Value!));
        using Logger serilog = config.CreateLogger();

        using IHost host = await StartAsync(NewKey(),
            more: services => services.AddSerilog(serilog),
            pipeline: app => app.UseSerilogRequestLogging(o => o.EnrichDiagnosticContext = RequestLoggingEnrichment.Enrich));
        using HttpClient client = host.GetTestServer().CreateClient();
        NotificationPreviewLinkResponse link = await IssueAsync(client, log.Id, userId);
        string token = TokenOf(link.Url);

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, link.Url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        List<string> lines = sink.Events
            .Select(e => e.RenderMessage() + " " + string.Join(' ', e.Properties.Select(p => $"{p.Key}={p.Value}")))
            .ToList();
        lines.Should().Contain(l => l.Contains($"/api/v1/notifications/{log.Id}/preview") && l.Contains("RequestPath="),
            "the request log runs and records the path");
        lines.Should().NotContain(l => l.Contains(token) || l.Contains(token.Split('.')[1]) || l.Contains("?t=") || l.Contains("QueryString"));
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "SynthCrate.API")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }
}
