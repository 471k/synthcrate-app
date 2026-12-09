using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D53 Part A (N24, DH1–DH5) on a real Identity store and a real Redis: the notice after "Set a password" (A1), the
/// generic 422 for an ID token the validator refuses (A2), and the per-account lockout for a password account's
/// confirmations, with the auth limiter on change-email (A4).
/// </summary>
[Collection("Database")]
public class AccountHardeningEndpointTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string DeleteUrl = "/api/v1/account/delete";
    private const string ChangeEmailUrl = "/api/v1/auth/change-email";
    private const string ChangePasswordUrl = "/api/v1/auth/change-password";
    private const string SetPasswordUrl = "/api/v1/account/set-password";
    private const string NonceUrl = "/api/v1/account/reauth/nonce";
    private const string LoginUrl = "/api/v1/auth/login";
    private const string NewPassword = "A-new-Passw0rd";
    private const string WrongPassword = "Not-the-Passw0rd";

    private readonly FakeOAuthTokenValidator _validator = new();
    private readonly MovableClock _clock = new(DateTimeOffset.UtcNow);

    private Task<IHost> StartAsync(Action<IServiceCollection>? more = null, Action<IApplicationBuilder>? pipeline = null) =>
        AccountApiHost.StartAsync(
            fixture,
            e =>
            {
                e.MapAuthEndpoints();
                e.MapAccountEndpoints();
            },
            _validator,
            services =>
            {
                services.AddAccountProofs(redis.Redis, _clock);
                more?.Invoke(services);
            },
            pipeline);

    private sealed record Account(Guid Id, string Email, string Sub)
    {
        public string Jwt => ApiTestHost.Token(Id, "listener");
    }

    private static async Task<Account> PasswordAccountAsync(IHost host)
    {
        string email = AccountApiHost.NewEmail();
        return new Account(await AccountApiHost.CreatePasswordAccountAsync(host, email), email, $"sub-{Guid.NewGuid():N}");
    }

    private static async Task<Account> GoogleAccountAsync(IHost host)
    {
        string email = AccountApiHost.NewEmail();
        string sub = $"sub-{Guid.NewGuid():N}";
        return new Account(await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", sub), email, sub);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, Account account, string password) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, DeleteUrl, account.Jwt, new DeleteMyAccountRequest(password));

    private static Task<HttpResponseMessage> ChangeEmailAsync(HttpClient client, Account account, string password) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, ChangeEmailUrl, account.Jwt, new RequestChangeEmailRequest(password, AccountApiHost.NewEmail()));

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, Account account, string current, string next = NewPassword) =>
        ApiTestHost.SendAsync(client, HttpMethod.Patch, ChangePasswordUrl, account.Jwt, new ChangePasswordRequest(current, next));

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, Account account, string password) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, LoginUrl, null, new LoginRequest(account.Email, password));

    private static async Task ShouldBe422Async(HttpResponseMessage response, string message)
    {
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(message);
    }

    private static async Task ShouldBeLockedOutAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().Should().Be("TOO_MANY_ATTEMPTS");
        body.RootElement.GetProperty("message").GetString().Should().Be(AccountProofVerifier.LockedOutMessage);
        int.Parse(response.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture)
            .Should().BeInRange(840, 900);
    }

    /// <summary>One wrong password on the given action, with the action's own sentence.</summary>
    private static async Task WrongOnAsync(HttpClient client, Account account, string action)
    {
        switch (action)
        {
            case "delete":
                await ShouldBe422Async(await DeleteAsync(client, account, WrongPassword), DeleteMyAccountHandler.WrongPasswordMessage);
                break;
            case "change-email":
                await ShouldBe422Async(await ChangeEmailAsync(client, account, WrongPassword), "Incorrect password.");
                break;
            default:
                await ShouldBe422Async(await ChangePasswordAsync(client, account, WrongPassword), "Incorrect password.");
                break;
        }
    }

    // ── A1: the notice after "Set a password" ───────────────────────────────────

    [Fact]
    public async Task SettingAPassword_SendsOneNotice_ToTheAccountsAddress_WithNoLinkNoTokenAndNoPassword()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        HttpResponseMessage nonceResponse = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, NonceUrl, account.Jwt, new ReauthNonceRequest("set-password"));
        string nonce = (await nonceResponse.Content.ReadFromJsonAsync<ReauthNonceResponse>())!.Nonce;
        string idToken = _validator.TokenFor(new OAuthUserInfo(account.Email, account.Sub, "Gia", true, _clock.GetUtcNow().UtcDateTime, nonce));
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();
        int before = mail.Emails.Count;

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, SetPasswordUrl, account.Jwt, new SetPasswordRequest(NewPassword, idToken)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        CapturingNotificationService.SentEmail notice = mail.Emails.Skip(before).Should().ContainSingle().Subject;
        notice.To.Should().Be(account.Email);
        notice.Subject.Should().Be("A password was added to your SynthCrate account");
        notice.Body.Should().Contain("A password was added to your SynthCrate account.");
        notice.Body.Should().Contain("If this wasn't you, contact us");
        notice.Body.Should().NotContain(NewPassword);
        notice.Body.Should().NotContain(idToken);
        notice.Body.Should().NotContain(nonce);
        notice.Body.Should().NotContain("href", "the notice carries no link at all");
        notice.Body.Should().NotContain("confirm=");
        notice.Body.Should().NotContain("token");
    }

    [Fact]
    public async Task ARefusedSetPassword_SendsNoNotice()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();
        int before = mail.Emails.Count;

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, SetPasswordUrl, account.Jwt, new SetPasswordRequest(NewPassword, "not-a-token")))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        mail.Emails.Skip(before).Should().BeEmpty();
    }

    // ── A2: an ID token the validator refuses ───────────────────────────────────

    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public async Task AMalformedIdToken_AtSignInAndSignUp_IsTheGeneric422_Not500(string provider)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage signIn = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, "/api/v1/auth/oauth/login", null, new OAuthLoginRequest(provider, "this.is-not.a-token"));
        HttpResponseMessage signUp = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, "/api/v1/auth/oauth/register", null, new RegisterOAuthUserRequest(provider, "this.is-not.a-token", "listener"));

        await ShouldBe422Async(signIn, OAuthLoginHandler.GenericFailureMessage);
        await ShouldBe422Async(signUp, OAuthLoginHandler.GenericFailureMessage);
    }

    // ── A4: a password account's confirmations share the AS10 lockout ───────────

    [Theory]
    [InlineData("delete")]
    [InlineData("change-email")]
    [InlineData("change-password")]
    public async Task FiveWrongPasswords_OnOneAction_LockAllThree_For15Minutes_EvenWithTheRightPassword(string action)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        Account bystander = await PasswordAccountAsync(host);

        for (int i = 0; i < ReauthProofService.MaxFailures; i++)
            await WrongOnAsync(client, account, action);

        await ShouldBeLockedOutAsync(await DeleteAsync(client, account, AccountApiHost.Password));
        await ShouldBeLockedOutAsync(await ChangeEmailAsync(client, account, AccountApiHost.Password));
        await ShouldBeLockedOutAsync(await ChangePasswordAsync(client, account, AccountApiHost.Password));

        // Nothing changed: the account is there and its password is the old one.
        (await SignInAsync(client, account, AccountApiHost.Password)).StatusCode.Should().Be(HttpStatusCode.OK,
            "ordinary sign-in is not part of this lockout, and the password did not change");
        // Per account: someone else confirms as usual.
        (await ChangePasswordAsync(client, bystander, AccountApiHost.Password)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task WrongPasswords_OnDifferentActions_CountTogether()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);

        await WrongOnAsync(client, account, "delete");
        await WrongOnAsync(client, account, "change-email");
        await WrongOnAsync(client, account, "change-password");
        await WrongOnAsync(client, account, "delete");
        await WrongOnAsync(client, account, "change-email");

        await ShouldBeLockedOutAsync(await ChangePasswordAsync(client, account, AccountApiHost.Password));
    }

    [Fact]
    public async Task TheRightPassword_ClearsTheCount()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        for (int i = 0; i < ReauthProofService.MaxFailures - 1; i++)
            await WrongOnAsync(client, account, "change-email");

        // Four wrong, then the right one: it goes through and the count starts again.
        (await ChangeEmailAsync(client, account, AccountApiHost.Password)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        for (int i = 0; i < ReauthProofService.MaxFailures - 1; i++)
            await WrongOnAsync(client, account, "change-password");

        (await ChangePasswordAsync(client, account, AccountApiHost.Password)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SignInAsync(client, account, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task WrongSignIns_DoNotCount_OrdinarySignInKeepsItsOwnLimit()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        for (int i = 0; i < ReauthProofService.MaxFailures + 1; i++)
            (await SignInAsync(client, account, WrongPassword)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        (await ChangePasswordAsync(client, account, AccountApiHost.Password)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ChangeEmail_HasTheAuthRateLimiter()
    {
        using IHost host = await StartAsync();

        RouteEndpoint endpoint = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == ChangeEmailUrl);
        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("auth");
    }

    [Fact]
    public async Task NoLogLine_CarriesAnEmail_APassword_OrAToken()
    {
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);

        for (int i = 0; i < ReauthProofService.MaxFailures; i++)
            await WrongOnAsync(client, account, i % 2 == 0 ? "change-password" : "change-email");
        await ShouldBeLockedOutAsync(await DeleteAsync(client, account, AccountApiHost.Password));
        await ShouldBe422Async(
            await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/oauth/login", null, new OAuthLoginRequest("google", "bad-id-token-for-logs")),
            OAuthLoginHandler.GenericFailureMessage);

        IReadOnlyList<string> lines = logs.Lines;
        lines.Should().Contain(l => l.Contains("was not confirmed") && l.Contains(account.Id.ToString()),
            "a refusal is logged with the user id");
        foreach (string secret in new[] { account.Email, WrongPassword, AccountApiHost.Password, NewPassword, "bad-id-token-for-logs" })
            lines.Should().NotContain(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }
}
