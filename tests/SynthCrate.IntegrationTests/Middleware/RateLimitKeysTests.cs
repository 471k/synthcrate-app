using System.Net;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using NSubstitute.Core;
using StackExchange.Redis;
using SynthCrate.API.Extensions;

namespace SynthCrate.IntegrationTests.Middleware;

/// <summary>
/// D68 phase F: the real <c>AddApiRateLimiting()</c> wiring, with Redis replaced by a counter that remembers its keys. No
/// policy puts an address in a key, and each of the new per-user limits answers 429 past its number, for that user only.
/// </summary>
public class RateLimitKeysTests
{
    private const string UserHeader = "X-Test-User";
    private const string Address = "203.0.113.77";

    private readonly Dictionary<string, long> _counts = [];

    private async Task<IHost> StartAsync()
    {
        IDatabase db = Substitute.For<IDatabase>();
        db.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]>(), Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns(call => Task.FromResult(Increment(call)));
        IConnectionMultiplexer redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).ReturnsForAnyArgs(db);

        return await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddSingleton(redis);
                    services.AddApiRateLimiting();
                });
                web.Configure(app =>
                {
                    app.Use((context, next) =>
                    {
                        context.Connection.RemoteIpAddress = IPAddress.Parse(Address);
                        if (context.Request.Headers.TryGetValue(UserHeader, out Microsoft.Extensions.Primitives.StringValues user))
                            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString())], "test"));
                        return next(context);
                    });
                    app.UseRouting();
                    app.UseRateLimiter();
                    app.UseEndpoints(e =>
                    {
                        foreach (string policy in Policies)
                            e.MapGet($"/{policy}", () => Results.NoContent()).RequireRateLimiting(policy);
                    });
                });
            })
            .StartAsync();
    }

    private RedisResult Increment(CallInfo call)
    {
        string key = call.ArgAt<RedisKey[]>(1)[0].ToString();
        long count = _counts[key] = _counts.GetValueOrDefault(key) + 1;
        return RedisResult.Create([RedisResult.Create(count), RedisResult.Create(3600L)], ResultType.Array);
    }

    private static readonly string[] Policies =
    [
        "auth", "public-write", "public-read", "billing", "upload-presign", "upload-complete", "track-create", "image-presign",
        "image-complete", "resend-verification", "support-attachment", "feedback-create", "feedback-message", "help-search-log",
        "preview-link", "report-create", "csp-report", "plays", "preview",
    ];

    private static async Task<HttpStatusCode> CallAsync(HttpClient client, string policy, Guid? userId)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"/{policy}");
        if (userId is not null) request.Headers.Add(UserHeader, userId.Value.ToString());
        using HttpResponseMessage response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task NoLimiterKey_HoldsAnAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        foreach (string policy in Policies)
        {
            await CallAsync(client, policy, null);
            await CallAsync(client, policy, Guid.NewGuid());
        }

        _counts.Keys.Should().HaveCountGreaterThanOrEqualTo(Policies.Length);
        _counts.Keys.Should().NotContain(k => k.Contains("203.0") || k.Contains("113.77"));
        // One key for the address, whoever is signed in.
        foreach (string policy in new[] { "auth", "public-read", "public-write" })
            _counts.Keys.Should().ContainSingle(k => k.StartsWith($"rl:{policy}:")).Which.Should().MatchRegex($"^rl:{policy}:a:[0-9a-f]{{64}}$");
    }

    [Theory]
    [InlineData("resend-verification", 5)]
    [InlineData("support-attachment", 10)]
    [InlineData("feedback-create", 10)]
    [InlineData("feedback-message", 60)]
    [InlineData("help-search-log", 120)]
    public async Task PastItsLimit_AUserGets429_AndSomebodyElseDoesNot(string policy, int limit)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid user = Guid.NewGuid();

        for (int i = 0; i < limit; i++) (await CallAsync(client, policy, user)).Should().Be(HttpStatusCode.NoContent);
        (await CallAsync(client, policy, user)).Should().Be(HttpStatusCode.TooManyRequests);

        (await CallAsync(client, policy, Guid.NewGuid())).Should().Be(HttpStatusCode.NoContent);
    }
}
