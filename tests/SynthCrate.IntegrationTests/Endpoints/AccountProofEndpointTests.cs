using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D51 P2 (AS3, AS4, AS7, AS10) on a real Identity store and a real Redis: the account's own details, the re-sign-in
/// nonce, the emailed confirmation link and its allowance, and the lockout. Every route acts on the signed-in user
/// only, and nothing returned or logged carries a provider account id, a nonce or a link token.
/// </summary>
[Collection("Database")]
public class AccountProofEndpointTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string MeUrl = "/api/v1/account/me";
    private const string NonceUrl = "/api/v1/account/reauth/nonce";
    private const string LinksUrl = "/api/v1/account/action-links";
    private const string OneSessionUrl = "/api/v1/account/sessions/{id:guid}";

    private readonly FakeOAuthTokenValidator _validator = new();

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
                services.AddAccountProofs(redis.Redis);
                more?.Invoke(services);
            },
            pipeline);

    private static string NewSub() => $"sub-{Guid.NewGuid():N}";

    private static string Listener(Guid userId) => ApiTestHost.Token(userId, "listener");

    private static CapturingNotificationService Mail(IHost host) => host.Services.GetRequiredService<CapturingNotificationService>();

    private List<string> RedisKeysOf(Guid user) =>
        redis.Redis.GetServer(redis.Redis.GetEndPoints()[0]).Keys(pattern: $"account:reauth:*{user:N}*").Select(k => k.ToString()).ToList();

    /// <summary>The token in the <c>?confirm=</c> of the link a mail carries.</summary>
    internal static string ConfirmTokenIn(string body)
    {
        int start = body.IndexOf("?confirm=", StringComparison.Ordinal) + "?confirm=".Length;
        int end = body.IndexOf('"', start);
        return Uri.UnescapeDataString(WebUtility.HtmlDecode(body[start..end]));
    }

    // ── Who may call ────────────────────────────────────────────────────────────

    [Fact]
    public async Task EveryRoute_Is401SignedOut()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, null, new ReauthNonceRequest("delete-account")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, null, new AccountActionLinkRequest("delete-account")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        Mail(host).Emails.Should().BeEmpty();
    }

    [Fact]
    public async Task EveryAccountRoute_IsListenerAndAbove_AndTheWritesCarryTheAuthRateLimit()
    {
        using IHost host = await StartAsync();
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        List<RouteEndpoint> account = source.Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1/account", StringComparison.Ordinal)).ToList();

        account.Should().NotBeEmpty();
        foreach (RouteEndpoint endpoint in account)
        {
            string name = endpoint.RoutePattern.RawText!;
            endpoint.Metadata.GetMetadata<IAllowAnonymous>().Should().BeNull(name);
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).Should().Contain("ListenerAndAbove", name);
            // No route names a user: each acts on the caller. One names a device (D68), and only the caller's own is found.
            if (name != OneSessionUrl) endpoint.RoutePattern.Parameters.Should().BeEmpty(name);
            bool isWrite = !endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("GET");
            if (isWrite) endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("auth", name);
        }
        account.Select(e => e.RoutePattern.RawText).Should().Contain([MeUrl, NonceUrl, LinksUrl, OneSessionUrl]);
    }

    // ── GET account/me (AS7) ────────────────────────────────────────────────────

    [Fact]
    public async Task Me_ForAnAccountWithAPassword()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        MyAccountResponse me = (await response.Content.ReadFromJsonAsync<MyAccountResponse>())!;
        (me.Email, me.HasPassword).Should().Be((email, true));
        me.SignInMethods.Should().Equal("password");
    }

    [Fact]
    public async Task Me_ForAGoogleOnlyAccount_NeverCarriesTheGoogleAccountId()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", sub);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string json = await response.Content.ReadAsStringAsync();
        json.Should().NotContain(sub);
        using JsonDocument body = JsonDocument.Parse(json);
        body.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("email", "hasPassword", "signInMethods", "emailConfirmed");
        body.RootElement.GetProperty("email").GetString().Should().Be(email);
        body.RootElement.GetProperty("hasPassword").GetBoolean().Should().BeFalse();
        body.RootElement.GetProperty("signInMethods").EnumerateArray().Select(m => m.GetString()).Should().Equal("google");
    }

    [Fact]
    public async Task Me_ForAnAccountWithAPassword_ThatAlsoSignedInWithGoogle_ListsBoth()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        // Otherwise this first Google sign-in takes the account over and removes the password (D68, SE7).
        await AccountApiHost.ConfirmEmailAsync(host, userId);
        string idToken = _validator.TokenFor(new OAuthUserInfo(email, sub, "Gia", true, DateTime.UtcNow, null));
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/oauth/login", null, new OAuthLoginRequest("google", idToken)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(userId));

        string json = await response.Content.ReadAsStringAsync();
        json.Should().NotContain(sub);
        MyAccountResponse me = JsonSerializer.Deserialize<MyAccountResponse>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        me.HasPassword.Should().BeTrue();
        me.SignInMethods.Should().Equal("password", "google");
    }

    [Fact]
    public async Task Me_ForAnAppleOnlyAccount_AndForOneWithNoStoredLoginYet()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid apple = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "apple", NewSub());
        // Signed up with Google before D51 and not signed in since: no login is stored yet.
        Guid legacy = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail());

        MyAccountResponse appleMe = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(apple))).Content.ReadFromJsonAsync<MyAccountResponse>())!;
        MyAccountResponse legacyMe = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(legacy))).Content.ReadFromJsonAsync<MyAccountResponse>())!;

        (appleMe.HasPassword, legacyMe.HasPassword).Should().Be((false, false));
        appleMe.SignInMethods.Should().Equal("apple");
        legacyMe.SignInMethods.Should().BeEmpty();
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("admin")]
    public async Task Me_IsTheCallersOwnAccount_ForEveryRole(string role)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email, role);
        await AccountApiHost.CreatePasswordAccountAsync(host, AccountApiHost.NewEmail());

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, ApiTestHost.Token(userId, role));

        (await response.Content.ReadFromJsonAsync<MyAccountResponse>())!.Email.Should().Be(email);
    }

    [Fact]
    public async Task Me_ForAnAccountThatNoLongerExists_Is404()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── POST account/reauth/nonce (AS3) ─────────────────────────────────────────

    [Theory]
    [InlineData("delete-account")]
    [InlineData("change-email")]
    [InlineData("set-password")]
    public async Task ANonce_Is32BytesInBase64Url_ExpiresIn5Minutes_AndIsStoredHashed(string action)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());
        DateTime before = DateTime.UtcNow;

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, Listener(userId), new ReauthNonceRequest(action));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ReauthNonceResponse nonce = (await response.Content.ReadFromJsonAsync<ReauthNonceResponse>())!;
        nonce.Nonce.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
        nonce.ExpiresAt.Should().BeOnOrAfter(before.AddMinutes(5)).And.BeOnOrBefore(DateTime.UtcNow.AddMinutes(5));
        string key = RedisKeysOf(userId).Single();
        key.Should().StartWith($"account:reauth:nonce:{userId:N}:{action}:").And.NotContain(nonce.Nonce);
    }

    [Fact]
    public async Task TwoNonces_AreDifferent_AndBothUsable()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());

        ReauthNonceResponse first = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, Listener(userId), new ReauthNonceRequest("delete-account")))
            .Content.ReadFromJsonAsync<ReauthNonceResponse>())!;
        ReauthNonceResponse second = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, Listener(userId), new ReauthNonceRequest("delete-account")))
            .Content.ReadFromJsonAsync<ReauthNonceResponse>())!;

        second.Nonce.Should().NotBe(first.Nonce);
        RedisKeysOf(userId).Should().HaveCount(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("transfer-account")]
    [InlineData("DELETE-ACCOUNT")]
    public async Task AnUnknownAction_Is422_OnBothRoutes_AndStoresAndSendsNothing(string action)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, Listener(userId), new ReauthNonceRequest(action)))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest(action)))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        RedisKeysOf(userId).Should().BeEmpty();
        Mail(host).Emails.Should().BeEmpty();
    }

    // ── POST account/action-links (AS4) ─────────────────────────────────────────

    [Theory]
    [InlineData("delete-account", "/account/delete", "Confirm deleting your SynthCrate account")]
    [InlineData("change-email", "/account/change-email", "Confirm changing your SynthCrate email")]
    [InlineData("set-password", "/account/set-password", "Confirm setting a SynthCrate password")]
    public async Task ALinkRequest_Is202_AndMailsTheAccountsCurrentAddress_ALinkToTheActionsPage(string action, string path, string subject)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "apple", NewSub());

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest(action));

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        CapturingNotificationService.SentEmail mail = Mail(host).Emails.Single();
        (mail.To, mail.Subject).Should().Be((email, subject));
        mail.Body.Should().Contain($"{new TestAppSettings().BaseUrl}{path}?confirm=").And.Contain("expires in 30 minutes");

        // The mailed token is this user's, for this action.
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IReauthProofService proofs = scope.ServiceProvider.GetRequiredService<IReauthProofService>();
        string token = ConfirmTokenIn(mail.Body);
        (await proofs.ConsumeActionLinkAsync(Guid.NewGuid(), action, token, default)).Should().Be(ActionLinkOutcome.OtherUser);
        (await proofs.ConsumeActionLinkAsync(userId, action, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
    }

    [Fact]
    public async Task ALink_GoesToTheAddressTheAccountHasNow_NotAnEarlierOne()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string old = AccountApiHost.NewEmail();
        string current = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, old, "google", NewSub());
        await AccountApiHost.SetEmailAsync(host, userId, current);

        await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest("delete-account"));

        Mail(host).Emails.Single().To.Should().Be(current);
    }

    [Fact]
    public async Task AnAccountWithAPassword_Gets202_AndNoMail()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, AccountApiHost.NewEmail());

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest("delete-account"));

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        Mail(host).Emails.Should().BeEmpty();
    }

    [Fact]
    public async Task TheFourthLinkRequestInAnHour_Is429_WithRetryAfter_AndAnotherUserIsNotAffected()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());
        Guid other = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());
        foreach (string action in new[] { "delete-account", "change-email", "set-password" })
        {
            (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest(action)))
                .StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        HttpResponseMessage fourth = await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest("delete-account"));

        fourth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        using JsonDocument body = JsonDocument.Parse(await fourth.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().Should().Be("TOO_MANY_ATTEMPTS");
        body.RootElement.GetProperty("message").GetString().Should().Be(RequestAccountActionLinkHandler.TooManyLinksMessage);
        int retryAfter = int.Parse(fourth.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture);
        retryAfter.Should().BeInRange(3500, 3600);
        Mail(host).Emails.Should().HaveCount(3);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(other), new AccountActionLinkRequest("delete-account")))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    // ── The lockout (AS10), on the real store ───────────────────────────────────

    [Fact]
    public async Task FiveFailedProofs_LockTheUserOutFor15Minutes_AndAnotherUserIsNotAffected()
    {
        using IHost host = await StartAsync();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", NewSub());
        Guid other = await AccountApiHost.CreatePasswordlessAccountAsync(host, AccountApiHost.NewEmail(), "google", NewSub());
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IAccountProofVerifier verifier = scope.ServiceProvider.GetRequiredService<IAccountProofVerifier>();
        IReauthProofService proofs = scope.ServiceProvider.GetRequiredService<IReauthProofService>();
        string goodLink = await proofs.IssueActionLinkAsync(userId, AccountActions.DeleteAccount, default);

        for (int i = 0; i < 5; i++)
        {
            Func<Task> bad = () => verifier.VerifyPasswordlessAsync(userId, email, AccountActions.DeleteAccount, new AccountProof(null, null, "not-a-link"), default);
            await bad.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);
        }

        Func<Task> locked = () => verifier.VerifyPasswordlessAsync(userId, email, AccountActions.DeleteAccount, new AccountProof(null, null, goodLink), default);
        TooManyAttemptsException refused = (await locked.Should().ThrowAsync<TooManyAttemptsException>()).Which;
        refused.RetryAfter.Should().BeGreaterThan(TimeSpan.FromMinutes(14)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(15));
        RedisKeysOf(userId).Should().Contain($"account:reauth:lockout:{userId:N}");

        string theirLink = await proofs.IssueActionLinkAsync(other, AccountActions.DeleteAccount, default);
        await verifier.VerifyPasswordlessAsync(other, "x@test.local", AccountActions.DeleteAccount, new AccountProof(null, null, theirLink), default);
    }

    // ── Logs (AS9) ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task NoLogLine_CarriesTheEmail_TheNonce_OrTheLinkToken()
    {
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", sub);

        await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, Listener(userId));
        ReauthNonceResponse nonce = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, Listener(userId), new ReauthNonceRequest("delete-account")))
            .Content.ReadFromJsonAsync<ReauthNonceResponse>())!;
        for (int i = 0; i < 4; i++)
            await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, Listener(userId), new AccountActionLinkRequest("delete-account"));
        string linkToken = ConfirmTokenIn(Mail(host).Emails[0].Body);

        IReadOnlyList<string> lines = logs.Lines;
        foreach (string url in new[] { MeUrl, NonceUrl, LinksUrl })
            lines.Should().Contain(l => l.StartsWith("HTTP ", StringComparison.Ordinal) && l.Contains(url), "the request log is on");
        foreach (string secret in new[] { email, sub, nonce.Nonce, linkToken, linkToken.Split('.')[0] })
            lines.Should().NotContain(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }
}
