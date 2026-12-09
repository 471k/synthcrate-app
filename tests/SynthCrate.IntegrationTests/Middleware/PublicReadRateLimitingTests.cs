using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using NSubstitute.Core;
using SynthCrate.API.Extensions;
using StackExchange.Redis;

namespace SynthCrate.IntegrationTests.Middleware;

/// <summary>
/// D53 (DS1, C1): the real <c>AddApiRateLimiting()</c> wiring answers 429 past the anonymous <c>public-read</c> limit
/// (120 a minute per client address), the policy catalog search carries (<c>CatalogSearchEndpointTests</c> checks the
/// endpoint's metadata). Redis is replaced by a stateful in-memory counter, as in <see cref="CspReportRateLimitingTests"/>.
/// </summary>
public class PublicReadRateLimitingTests
{
    private const int DefaultLimit = 120;

    [Fact]
    public async Task PastTheLimit_AnonymousReadsGet429()
    {
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        List<HttpStatusCode> codes = [];
        for (int i = 0; i < DefaultLimit + 1; i++)
            codes.Add((await client.GetAsync("/search-probe?q=night")).StatusCode);

        codes.Take(DefaultLimit).Should().AllSatisfy(c => c.Should().Be(HttpStatusCode.OK));
        codes[DefaultLimit].Should().Be(HttpStatusCode.TooManyRequests);
    }

    private static async Task<IHost> BuildHost()
    {
        IDatabase fakeDb = FakeCountingRedis();
        IConnectionMultiplexer redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).ReturnsForAnyArgs(fakeDb);

        return await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddSingleton(redis);
                    services.AddAuthentication();
                    services.AddAuthorization();
                    services.AddApiRateLimiting();
                });
                web.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseRateLimiter();
                    app.UseAuthorization();
                    app.UseEndpoints(e => e.MapGet("/search-probe", () => Results.Ok()).AllowAnonymous().RequireRateLimiting("public-read"));
                });
            })
            .StartAsync();
    }

    private static IDatabase FakeCountingRedis()
    {
        Dictionary<string, long> counts = [];

        RedisResult Increment(CallInfo callInfo)
        {
            string key = callInfo.ArgAt<RedisKey[]>(1)[0].ToString()!;
            long count = counts.TryGetValue(key, out long existing) ? existing + 1 : 1;
            counts[key] = count;
            return RedisResult.Create([RedisResult.Create(count), RedisResult.Create(60L)], ResultType.Array);
        }

        IDatabase db = Substitute.For<IDatabase>();
        db.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]>(), Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>())
            .Returns(callInfo => Task.FromResult(Increment(callInfo)));
        return db;
    }
}
