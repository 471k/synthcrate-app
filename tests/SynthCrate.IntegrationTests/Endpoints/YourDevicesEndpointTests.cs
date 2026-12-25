using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;
using static SynthCrate.IntegrationTests.Infrastructure.SessionHttp;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68 phase B (SE5, SE6, SE9) over HTTP on a real database and Redis: sign-out ends the session on the server, a reset
/// ends all of them, a password change all the others, and "Your devices" acts on the caller's own sessions only.
/// </summary>
[Collection("Database")]
public class YourDevicesEndpointTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string LogoutUrl = "/api/v1/auth/logout";
    private const string SessionsUrl = "/api/v1/account/sessions";
    private const string EndOthersUrl = "/api/v1/account/sessions/end-others";
    private const string NewPassword = "A-new-Passw0rd";
    private const string FirefoxOnWindows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0";

    private sealed record Setup(IHost Host, HttpClient Client, string Email, Guid UserId) : IDisposable
    {
        public IReadOnlyList<CapturingNotificationService.SentEmail> MailTo(string address) =>
            Host.Services.GetRequiredService<CapturingNotificationService>().Emails.Where(m => m.To == address).ToList();

        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
        }
    }

    private async Task<Setup> StartAsync(string role = "listener", Action<IServiceCollection>? more = null)
    {
        IHost host = await AccountApiHost.StartAsync(
            fixture,
            e =>
            {
                e.MapAuthEndpoints();
                e.MapAccountEndpoints();
            },
            new FakeOAuthTokenValidator(),
            services =>
            {
                services.AddAccountProofs(redis.Redis);
                services.AddSingleton<IEndedSessionMarks, RedisEndedSessionMarks>();
                more?.Invoke(services);
            });
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email, role);
        return new Setup(host, host.GetTestServer().CreateClient(), email, userId);
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string url, string? token, object? body = null)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(client, method, url, token, body);
        return response.StatusCode;
    }

    private static async Task<IReadOnlyList<MySessionResponse>> DevicesAsync(HttpClient client, AuthResponse tokens)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, SessionsUrl, tokens.AccessToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<MySessionResponse>>())!;
    }

    // ── Sign-out ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task AfterSignOut_NeitherTokenWorks_AndTheOtherDeviceStaysSignedIn()
    {
        using Setup s = await StartAsync();
        AuthResponse laptop = await SignInAsync(s.Client, s.Email);
        AuthResponse phone = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Post, LogoutUrl, null, new LogoutRequest(laptop.RefreshToken))).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, laptop);
        await ShouldBeOpenAsync(s.Client, phone);
    }

    [Fact]
    public async Task SignOut_WithTheTokenJustReplaced_EndsTheSession()
    {
        // A sign-out during a renewal: the page still holds the token the renewal has just replaced.
        using Setup s = await StartAsync();
        AuthResponse first = await SignInAsync(s.Client, s.Email);
        AuthResponse renewed = (await RenewAsync(s.Client, first.RefreshToken)).Tokens!;

        (await SendAsync(s.Client, HttpMethod.Post, LogoutUrl, null, new LogoutRequest(first.RefreshToken))).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, renewed);
    }

    [Fact]
    public async Task SignOut_AnswersTheSameForATokenNobodyHas_AndEndsNothing()
    {
        using Setup s = await StartAsync();
        AuthResponse tokens = await SignInAsync(s.Client, s.Email);

        foreach (string unknown in new[] { "not-a-token", $"{Guid.NewGuid()}.{new string('A', 43)}", $"{SessionIdOf(tokens)}.{new string('A', 43)}" })
            (await SendAsync(s.Client, HttpMethod.Post, LogoutUrl, null, new LogoutRequest(unknown))).Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(s.Client, HttpMethod.Post, LogoutUrl, null, new LogoutRequest(string.Empty))).Should().Be(HttpStatusCode.UnprocessableEntity);

        await ShouldBeOpenAsync(s.Client, tokens);
    }

    // ── Reset and change ───────────────────────────────────────────────────────

    [Fact]
    public async Task AfterAReset_NoOlderSessionWorks_TheEmailIsConfirmed_AndTheOwnerIsTold()
    {
        using Setup s = await StartAsync();
        AuthResponse laptop = await SignInAsync(s.Client, s.Email);
        AuthResponse phone = await SignInAsync(s.Client, s.Email);
        string token = await ResetTokenAsync(s.Host, s.Email);

        (await SendAsync(s.Client, HttpMethod.Post, "/api/v1/auth/reset-password", null, new ResetPasswordRequest(s.Email, token, NewPassword)))
            .Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, laptop);
        await ShouldBeOverAsync(s.Client, phone);
        await ShouldBeOpenAsync(s.Client, await SignInAsync(s.Client, s.Email, NewPassword));
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Users.SingleAsync(u => u.Id == s.UserId.ToString())).EmailConfirmed.Should().BeTrue();
        CapturingNotificationService.SentEmail notice = s.MailTo(s.Email).Should().ContainSingle().Subject;
        notice.Subject.Should().Be(AccountNotices.PasswordChangedSubject);
        notice.Body.Should().NotContain("href").And.NotContain(token).And.NotContain(NewPassword);
    }

    [Fact]
    public async Task ARefusedReset_ChangesNothing()
    {
        using Setup s = await StartAsync();
        AuthResponse tokens = await SignInAsync(s.Client, s.Email);
        string token = await ResetTokenAsync(s.Host, s.Email);

        (await SendAsync(s.Client, HttpMethod.Post, "/api/v1/auth/reset-password", null, new ResetPasswordRequest(s.Email, "made-up", NewPassword)))
            .Should().NotBe(HttpStatusCode.NoContent);
        // The right link with a password the policy refuses.
        (await SendAsync(s.Client, HttpMethod.Post, "/api/v1/auth/reset-password", null, new ResetPasswordRequest(s.Email, token, "no-digits-here")))
            .Should().Be(HttpStatusCode.UnprocessableEntity);

        await ShouldBeOpenAsync(s.Client, tokens);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Users.SingleAsync(u => u.Id == s.UserId.ToString())).EmailConfirmed.Should().BeFalse();
        s.MailTo(s.Email).Should().BeEmpty();
    }

    [Fact]
    public async Task AfterAPasswordChange_OnlyTheDeviceThatChangedItStaysSignedIn_AndTheOwnerIsTold()
    {
        using Setup s = await StartAsync();
        AuthResponse here = await SignInAsync(s.Client, s.Email);
        AuthResponse elsewhere = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Patch, "/api/v1/auth/change-password", here.AccessToken,
            new ChangePasswordRequest(AccountApiHost.Password, NewPassword))).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, elsewhere);
        await ShouldBeOpenAsync(s.Client, here);
        s.MailTo(s.Email).Should().ContainSingle().Which.Subject.Should().Be(AccountNotices.PasswordChangedSubject);
    }

    [Fact]
    public async Task AMailFailure_DoesNotUndoThePasswordChange_AndItsLogHoldsNoAddress()
    {
        using LogCapture logs = new();
        using Setup s = await StartAsync(more: services =>
        {
            logs.AddTo(services);
            services.AddSingleton<INotificationService>(new FailingMail());
        });
        AuthResponse here = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Patch, "/api/v1/auth/change-password", here.AccessToken,
            new ChangePasswordRequest(AccountApiHost.Password, NewPassword))).Should().Be(HttpStatusCode.NoContent);

        await SignInAsync(s.Client, s.Email, NewPassword);
        logs.Lines.Should().ContainSingle(l => l.Contains("Failed to send a sign-in notice")).Which.Should().Contain(s.UserId.ToString());
        logs.Lines.Should().NotContain(l => l.Contains(s.Email));
    }

    private sealed class FailingMail : INotificationService
    {
        public Task SendEmailAsync(string to, string subject, string body, CancellationToken ct = default) =>
            throw new InvalidOperationException($"The server refused {to}.");

        public Task SendEmailAsync(string to, string subject, string body, string? replyTo, CancellationToken ct = default) =>
            SendEmailAsync(to, subject, body, ct);

        public Task SendSmsAsync(string to, string body, CancellationToken ct = default) => Task.CompletedTask;
    }

    // ── "Your devices" ─────────────────────────────────────────────────────────

    [Fact]
    public async Task TheList_HoldsTheCallersOpenSessionsOnly_ThisDeviceFirst_AndNoToken()
    {
        using Setup s = await StartAsync();
        string otherEmail = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(s.Host, otherEmail);
        AuthResponse stranger = await SignInAsync(s.Client, otherEmail);
        AuthResponse ended = await SignInAsync(s.Client, s.Email);
        await SendAsync(s.Client, HttpMethod.Post, LogoutUrl, null, new LogoutRequest(ended.RefreshToken));
        s.Client.DefaultRequestHeaders.UserAgent.ParseAdd(FirefoxOnWindows);
        AuthResponse here = await SignInAsync(s.Client, s.Email);
        s.Client.DefaultRequestHeaders.UserAgent.Clear();
        AuthResponse phone = await SignInAsync(s.Client, s.Email);

        IReadOnlyList<MySessionResponse> devices = await DevicesAsync(s.Client, here);

        devices.Select(d => d.Id).Should().Equal(SessionIdOf(here), SessionIdOf(phone));
        devices[0].IsCurrent.Should().BeTrue();
        devices[0].Device.Should().Be("Firefox on Windows");
        devices[1].IsCurrent.Should().BeFalse();
        devices[1].Device.Should().BeNull();
        using HttpResponseMessage raw = await ApiTestHost.SendAsync(s.Client, HttpMethod.Get, SessionsUrl, here.AccessToken);
        string json = await raw.Content.ReadAsStringAsync();
        json.Should().NotContain(SessionIdOf(stranger).ToString()).And.NotContainEquivalentOf("hash").And.NotContainEquivalentOf("token");
    }

    [Fact]
    public async Task ADevice_CanBeSignedOutFromAnother()
    {
        using Setup s = await StartAsync();
        AuthResponse here = await SignInAsync(s.Client, s.Email);
        AuthResponse phone = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Delete, $"{SessionsUrl}/{SessionIdOf(phone)}", here.AccessToken)).Should().Be(HttpStatusCode.NoContent);
        // Again, from a list that is out of date: it is signed out, which is what was asked.
        (await SendAsync(s.Client, HttpMethod.Delete, $"{SessionsUrl}/{SessionIdOf(phone)}", here.AccessToken)).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, phone);
        await ShouldBeOpenAsync(s.Client, here);
    }

    [Theory]
    [InlineData("listener")]
    [InlineData("admin")]
    public async Task AnotherUsersSession_Is404_ForAdminsToo_AndStaysOpen(string role)
    {
        using Setup s = await StartAsync(role);
        string otherEmail = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(s.Host, otherEmail);
        AuthResponse theirs = await SignInAsync(s.Client, otherEmail);
        AuthResponse mine = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Delete, $"{SessionsUrl}/{SessionIdOf(theirs)}", mine.AccessToken)).Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(s.Client, HttpMethod.Delete, $"{SessionsUrl}/{Guid.NewGuid()}", mine.AccessToken)).Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(s.Client, HttpMethod.Post, EndOthersUrl, mine.AccessToken)).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOpenAsync(s.Client, theirs);
    }

    [Fact]
    public async Task EndOthers_LeavesOnlyThisDevice()
    {
        using Setup s = await StartAsync();
        AuthResponse phone = await SignInAsync(s.Client, s.Email);
        AuthResponse here = await SignInAsync(s.Client, s.Email);
        AuthResponse tablet = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Post, EndOthersUrl, here.AccessToken)).Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, phone);
        await ShouldBeOverAsync(s.Client, tablet);
        (await DevicesAsync(s.Client, here)).Should().ContainSingle().Which.IsCurrent.Should().BeTrue();
        await ShouldBeOpenAsync(s.Client, here);
    }

    [Fact]
    public async Task TheListAndItsActions_NeedASignedInCaller()
    {
        using Setup s = await StartAsync();

        (await SendAsync(s.Client, HttpMethod.Get, SessionsUrl, null)).Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(s.Client, HttpMethod.Delete, $"{SessionsUrl}/{Guid.NewGuid()}", null)).Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(s.Client, HttpMethod.Post, EndOthersUrl, null)).Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── Deletion ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeletingTheAccount_LeavesNoSessionRow_AndStopsEveryDevice()
    {
        using Setup s = await StartAsync();
        AuthResponse here = await SignInAsync(s.Client, s.Email);
        AuthResponse phone = await SignInAsync(s.Client, s.Email);

        (await SendAsync(s.Client, HttpMethod.Post, "/api/v1/account/delete", here.AccessToken, new DeleteMyAccountRequest(AccountApiHost.Password)))
            .Should().Be(HttpStatusCode.NoContent);

        await ShouldBeOverAsync(s.Client, here);
        await ShouldBeOverAsync(s.Client, phone);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.UserSessions.AnyAsync(u => u.UserId == s.UserId)).Should().BeFalse();
    }
}
