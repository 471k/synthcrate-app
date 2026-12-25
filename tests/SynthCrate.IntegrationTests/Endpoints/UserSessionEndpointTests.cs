using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using SynthCrate.API.Endpoints;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68 phase A (SE1 to SE4) over HTTP on a real database and a real Redis: one session per sign-in, rotation with a
/// 60-second grace, reuse, the limit of 20, and the access token that stops with its session.
/// </summary>
[Collection("Database")]
public class UserSessionEndpointTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string LoginUrl = "/api/v1/auth/login";
    private const string RefreshUrl = "/api/v1/auth/refresh";
    private const string MeUrl = "/api/v1/account/me";
    private const string FirefoxOnWindows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0";

    private readonly MovableClock _clock = new(DateTimeOffset.UtcNow);

    private Task<IHost> StartAsync(IConnectionMultiplexer? connection = null, Action<IServiceCollection>? more = null) =>
        AccountApiHost.StartAsync(
            fixture,
            e =>
            {
                e.MapAuthEndpoints();
                e.MapAccountEndpoints();
            },
            new FakeOAuthTokenValidator(),
            services =>
            {
                services.AddAccountProofs(connection ?? redis.Redis, _clock);
                services.AddSingleton<IEndedSessionMarks, RedisEndedSessionMarks>();
                more?.Invoke(services);
            });

    private static async Task<AuthResponse> SignInAsync(HttpClient client, string email)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, LoginUrl, null, new LoginRequest(email, AccountApiHost.Password));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private static async Task<(HttpStatusCode Status, AuthResponse? Tokens)> RenewAsync(HttpClient client, string refreshToken)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, RefreshUrl, null, new RefreshTokenRequest(refreshToken));
        if (response.StatusCode == HttpStatusCode.OK) return (response.StatusCode, await response.Content.ReadFromJsonAsync<AuthResponse>());

        // The web client reads exactly this refusal as "signed out" (baseQuery.ts).
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be("Invalid refresh token.");
        return (response.StatusCode, null);
    }

    private static async Task<HttpStatusCode> StatusOfMeAsync(HttpClient client, string accessToken)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, accessToken);
        return response.StatusCode;
    }

    private static Guid SessionIdOf(AuthResponse tokens) => Guid.Parse(tokens.RefreshToken.Split('.')[0]);

    private async Task<UserSession> RowAsync(AuthResponse tokens)
    {
        Guid id = SessionIdOf(tokens);
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.UserSessions.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    /// <summary>A host with one password account, and a client for it.</summary>
    private async Task<(IHost Host, HttpClient Client, string Email, Guid UserId)> StartWithAccountAsync(
        IConnectionMultiplexer? connection = null, Action<IServiceCollection>? more = null)
    {
        IHost host = await StartAsync(connection, more);
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        return (host, host.GetTestServer().CreateClient(), email, userId);
    }

    // ── SE1: one session per sign-in ───────────────────────────────────────────

    [Fact]
    public async Task TwoSignIns_BothRenew()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;

        AuthResponse laptop = await SignInAsync(client, email);
        AuthResponse phone = await SignInAsync(client, email);

        (await RenewAsync(client, laptop.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
        (await RenewAsync(client, phone.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ASession_KeepsTheDevicesLabel_AndNoStoredColumnHoldsAUsableToken()
    {
        (IHost host, HttpClient client, string email, Guid userId) = await StartWithAccountAsync();
        using IHost _h = host;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(FirefoxOnWindows);
        AuthResponse first = await SignInAsync(client, email);
        AuthResponse second = (await RenewAsync(client, first.RefreshToken)).Tokens!;

        UserSession row = await RowAsync(second);
        row.UserId.Should().Be(userId);
        row.DeviceLabel.Should().Be("Firefox on Windows");
        row.PreviousTokenHash.Should().NotBeNull();

        List<string> stored = [];
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            foreach (Microsoft.EntityFrameworkCore.Metadata.IProperty property in db.Entry(row).Metadata.GetProperties())
                if (db.Entry(row).Property(property.Name).CurrentValue?.ToString() is string value) stored.Add(value);
            (await db.UserTokens.AnyAsync(t => t.UserId == userId.ToString())).Should().BeFalse();
        }
        stored.Should().NotContain(v => v.Contains(second.RefreshToken) || v.Contains(second.RefreshToken.Split('.')[1])
            || v.Contains(first.RefreshToken.Split('.')[1]) || v.Contains(FirefoxOnWindows));
        foreach (string value in stored)
        {
            (await RenewAsync(client, value)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await RenewAsync(client, $"{row.Id}.{value}")).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        }
        (await RenewAsync(client, second.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    // ── SE2: rotation, the 60 seconds, and reuse ───────────────────────────────

    [Fact]
    public async Task AReplacedToken_StillRenewsAt59Seconds()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse signedIn = await SignInAsync(client, email);
        (await RenewAsync(client, signedIn.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);

        _clock.Advance(TimeSpan.FromSeconds(59));

        (HttpStatusCode status, AuthResponse? tokens) = await RenewAsync(client, signedIn.RefreshToken);
        status.Should().Be(HttpStatusCode.OK);
        (await RenewAsync(client, tokens!.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AReplacedToken_At61Seconds_EndsThatSession_AndNotTheOther()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse copied = await SignInAsync(client, email);
        AuthResponse other = await SignInAsync(client, email);
        AuthResponse renewed = (await RenewAsync(client, copied.RefreshToken)).Tokens!;

        _clock.Advance(TimeSpan.FromSeconds(61));

        (await RenewAsync(client, copied.RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await RenewAsync(client, renewed.RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await RowAsync(copied)).EndReason.Should().Be(SessionEndReason.TokenReused);
        (await StatusOfMeAsync(client, renewed.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);

        (await RenewAsync(client, other.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
        (await StatusOfMeAsync(client, other.AccessToken)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AMadeUpSecret_IsRefused_AndEndsNothing()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse first = await SignInAsync(client, email);
        AuthResponse renewed = (await RenewAsync(client, first.RefreshToken)).Tokens!;
        _clock.Advance(TimeSpan.FromMinutes(5));
        string sessionId = SessionIdOf(first).ToString();

        foreach (string madeUp in new[]
        {
            $"{sessionId}.{new string('A', 43)}", $"{sessionId}.", sessionId, $"{Guid.NewGuid()}.{new string('A', 43)}",
            "not-a-token", $"{sessionId}.{new string('A', 5000)}",
        })
        {
            (await RenewAsync(client, madeUp)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        }

        (await RowAsync(first)).EndedAt.Should().BeNull();
        (await RenewAsync(client, renewed.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RenewalsAtTheSameMoment_LeaveOneValidToken()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse signedIn = await SignInAsync(client, email);

        (HttpStatusCode Status, AuthResponse? Tokens)[] both = await Task.WhenAll(
            RenewAsync(client, signedIn.RefreshToken), RenewAsync(client, signedIn.RefreshToken));

        both.Should().OnlyContain(r => r.Status == HttpStatusCode.OK);
        List<string> tokens = both.Select(r => r.Tokens!.RefreshToken).ToList();
        tokens.Should().OnlyHaveUniqueItems();
        string current = (await RowAsync(signedIn)).TokenHash;
        string valid = tokens.Should().ContainSingle(t => Sha256(t) == current).Subject;

        _clock.Advance(TimeSpan.FromSeconds(61));
        (await RenewAsync(client, valid)).Status.Should().Be(HttpStatusCode.OK);
        (await RenewAsync(client, tokens.Single(t => t != valid))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    private static string Sha256(string token) => Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    // ── SE3: 30 days after the last renewal, and at most 20 ────────────────────

    [Fact]
    public async Task ASession_Ends30DaysAfterItsLastRenewal()
    {
        (IHost host, HttpClient client, string email, Guid _) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse signedIn = await SignInAsync(client, email);

        _clock.Advance(TimeSpan.FromDays(29));
        AuthResponse renewed = (await RenewAsync(client, signedIn.RefreshToken)).Tokens!;
        _clock.Advance(TimeSpan.FromDays(29));
        renewed = (await RenewAsync(client, renewed.RefreshToken)).Tokens!;
        _clock.Advance(TimeSpan.FromDays(30));

        (await RenewAsync(client, renewed.RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task TwentyOneSignIns_LeaveTwenty_AndTheOldestIsTheOneThatEnds()
    {
        (IHost host, HttpClient client, string email, Guid userId) = await StartWithAccountAsync();
        using IHost _h = host;
        List<AuthResponse> signIns = [];
        for (int i = 0; i < 21; i++)
        {
            signIns.Add(await SignInAsync(client, email));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        await using (AppDbContext db = fixture.CreateDbContext())
            (await db.UserSessions.CountAsync(s => s.UserId == userId && s.EndedAt == null)).Should().Be(20);
        (await RowAsync(signIns[0])).EndReason.Should().Be(SessionEndReason.TooManySessions);
        (await RenewAsync(client, signIns[0].RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await StatusOfMeAsync(client, signIns[0].AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await RenewAsync(client, signIns[1].RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    // ── SE4: the access token stops with its session ───────────────────────────

    private static async Task EndAsync(IHost host, Guid userId, AuthResponse tokens)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IUserSessionService sessions = scope.ServiceProvider.GetRequiredService<IUserSessionService>();
        (await sessions.EndAsync(userId, SessionIdOf(tokens), SessionEndReason.SignedOut, default)).Should().BeTrue();
    }

    [Fact]
    public async Task AnEndedSessionsAccessToken_IsRefusedAtOnce_AndTheMarkLivesAsLongAsTheToken()
    {
        (IHost host, HttpClient client, string email, Guid userId) = await StartWithAccountAsync();
        using IHost _h = host;
        AuthResponse ended = await SignInAsync(client, email);
        AuthResponse open = await SignInAsync(client, email);
        (await StatusOfMeAsync(client, ended.AccessToken)).Should().Be(HttpStatusCode.OK);

        await EndAsync(host, userId, ended);

        (await StatusOfMeAsync(client, ended.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusOfMeAsync(client, open.AccessToken)).Should().Be(HttpStatusCode.OK);
        TimeSpan? ttl = await redis.Redis.GetDatabase().KeyTimeToLiveAsync(RedisEndedSessionMarks.Key(SessionIdOf(ended)));
        ttl.Should().BeGreaterThan(TimeSpan.FromMinutes(15)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(16));
    }

    [Fact]
    public async Task WhenRedisIsDown_AnEndedSessionsAccessToken_Passes_WithAWarningThatNamesNobody()
    {
        using LogCapture logs = new();
        await using ConnectionMultiplexer down = await ConnectionMultiplexer.ConnectAsync(
            "127.0.0.1:1,abortConnect=false,connectTimeout=200,syncTimeout=200,asyncTimeout=200,connectRetry=1");
        (IHost host, HttpClient client, string email, Guid userId) = await StartWithAccountAsync(down, logs.AddTo);
        using IHost _h = host;
        AuthResponse tokens = await SignInAsync(client, email);
        await EndAsync(host, userId, tokens);

        (await StatusOfMeAsync(client, tokens.AccessToken)).Should().Be(HttpStatusCode.OK);

        // Its refresh token is refused all the same: that check is on the database.
        (await RenewAsync(client, tokens.RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        logs.Lines.Should().Contain(l => l.Contains("an access token was accepted without checking"));
        logs.Lines.Should().Contain(l => l.Contains("ended session(s) not marked"));
        string session = SessionIdOf(tokens).ToString();
        logs.Lines.Where(l => l.Contains("Redis unavailable")).Should().NotContain(l =>
            l.Contains(session) || l.Contains(session.Replace("-", string.Empty)) || l.Contains(email) || l.Contains(tokens.RefreshToken.Split('.')[1]));
    }

    [Fact]
    public async Task AnAccessTokenWithoutASession_IsAccepted_UntilItExpires()
    {
        (IHost host, HttpClient client, string _, Guid userId) = await StartWithAccountAsync();
        using IHost _h = host;

        (await StatusOfMeAsync(client, ApiTestHost.Token(userId, "listener"))).Should().Be(HttpStatusCode.OK);
    }
}
