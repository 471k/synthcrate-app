using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D51 P3 (AS2, AS5, AS6, AS9, AS10, PD113) on a real Identity store and a real Redis: deleting the account, changing
/// its email and setting a password, for an account without a password (a fresh Google re-sign-in or the emailed
/// single-use link) and, unchanged, for an account with one. Google is <see cref="FakeOAuthTokenValidator"/>; the
/// emailed link is read from the captured mail, as a person reads their inbox.
/// </summary>
[Collection("Database")]
public class AccountActionEndpointTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string DeleteUrl = "/api/v1/account/delete";
    private const string ChangeEmailUrl = "/api/v1/auth/change-email";
    private const string SetPasswordUrl = "/api/v1/account/set-password";
    private const string NonceUrl = "/api/v1/account/reauth/nonce";
    private const string LinksUrl = "/api/v1/account/action-links";
    private const string MeUrl = "/api/v1/account/me";
    private const string GenericFailure = "We couldn't confirm it's you. Try again.";
    private const string NewPassword = "A-new-Passw0rd";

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

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private sealed record Account(Guid Id, string Email, string Sub)
    {
        public string Jwt => ApiTestHost.Token(Id, "listener");
    }

    private static string NewSub() => $"sub-{Guid.NewGuid():N}";

    /// <summary>An account without a password that signs in with Google (its login is stored, as sign-up stores it).</summary>
    private static async Task<Account> GoogleAccountAsync(IHost host)
    {
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid id = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", sub);
        return new Account(id, email, sub);
    }

    /// <summary>
    /// An account without a password whose Google login isn't stored yet: signed up with Google before D51 and not
    /// signed in since. <c>Sub</c> is the Google account it would sign in with.
    /// </summary>
    private static async Task<Account> UnlinkedGoogleAccountAsync(IHost host)
    {
        string address = AccountApiHost.NewEmail();
        return new Account(await AccountApiHost.CreatePasswordlessAccountAsync(host, address), address, NewSub());
    }

    private static async Task<Account> PasswordAccountAsync(IHost host)
    {
        string email = AccountApiHost.NewEmail();
        Guid id = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        return new Account(id, email, NewSub());
    }

    private static async Task<string> NonceAsync(HttpClient client, Account account, string action)
    {
        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, NonceUrl, account.Jwt, new ReauthNonceRequest(action));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ReauthNonceResponse>())!.Nonce;
    }

    /// <summary>What Google would send back for this account after a re-sign-in started with <paramref name="nonce"/>.</summary>
    private string GoogleToken(
        Account account, string? nonce, string? email = null, string? sub = null, bool verified = true, TimeSpan? age = null, bool noIat = false) =>
        _validator.TokenFor(new OAuthUserInfo(
            email ?? account.Email, sub ?? account.Sub, "Gia", verified,
            noIat ? null : _clock.GetUtcNow().UtcDateTime - (age ?? TimeSpan.Zero), nonce));

    private async Task<string> FreshGoogleTokenAsync(HttpClient client, Account account, string action) =>
        GoogleToken(account, await NonceAsync(client, account, action));

    /// <summary>Asks for the emailed link and reads its token from the mail, as the account's owner would open it.</summary>
    private static async Task<string> LinkTokenAsync(IHost host, HttpClient client, Account account, string action)
    {
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();
        int before = mail.Emails.Count;
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LinksUrl, account.Jwt, new AccountActionLinkRequest(action)))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
        CapturingNotificationService.SentEmail sent = mail.Emails.Skip(before).Single();
        sent.To.Should().Be(account.Email);
        return AccountProofEndpointTests.ConfirmTokenIn(sent.Body);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, Account account, DeleteMyAccountRequest request) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, DeleteUrl, account.Jwt, request);

    private static Task<HttpResponseMessage> ChangeEmailAsync(HttpClient client, Account account, RequestChangeEmailRequest request) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, ChangeEmailUrl, account.Jwt, request);

    private static Task<HttpResponseMessage> SetPasswordAsync(HttpClient client, Account account, SetPasswordRequest request) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, SetPasswordUrl, account.Jwt, request);

    private static async Task ShouldBe422Async(HttpResponseMessage response, string message)
    {
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(message);
    }

    private async Task<bool> ExistsAsync(Account account)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Users.AnyAsync(u => u.Id == account.Id.ToString());
    }

    private async Task<List<AuditLogEntry>> AuditAsync(Account account)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.AuditLogEntries.AsNoTracking().Where(a => a.TargetId == account.Id).OrderBy(a => a.CreatedAt).ToListAsync();
    }

    /// <summary>The method an audit row recorded (AS9). The row holds nothing else.</summary>
    private static string MethodOf(AuditLogEntry audit)
    {
        using JsonDocument metadata = JsonDocument.Parse(audit.Metadata);
        metadata.RootElement.EnumerateObject().Select(p => p.Name).Should().Equal("method");
        return metadata.RootElement.GetProperty("method").GetString()!;
    }

    private static async Task<bool> HasPasswordAsync(IHost host, Account account)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityService>().HasPasswordAsync(account.Id, default);
    }

    private static async Task<string?> EmailOfAsync(IHost host, Account account)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityService>().GetUserEmailAsync(account.Id, default);
    }

    /// <summary>Opens the confirmation link the new address received (the app's page calls this API route with the same query).</summary>
    private static async Task ConfirmNewEmailAsync(IHost host, HttpClient client, string newEmail)
    {
        CapturingNotificationService.SentEmail sent = host.Services.GetRequiredService<CapturingNotificationService>().Emails.Last(m => m.To == newEmail);
        string query = WebUtility.HtmlDecode(Regex.Match(sent.Body, "confirm-change-email\\?([^\"]+)\"").Groups[1].Value);
        HttpResponseMessage response = await client.GetAsync($"/api/v1/auth/confirm-change-email?{query}");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    private async Task<JwtSecurityToken> SignInWithGoogleAsync(HttpClient client, string googleEmail, string sub)
    {
        string idToken = _validator.TokenFor(new OAuthUserInfo(googleEmail, sub, "Gia", true, DateTime.UtcNow, null));
        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/oauth/login", null, new OAuthLoginRequest("google", idToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        AuthResponse auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        return new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
    }

    private static string SubjectOf(JwtSecurityToken jwt) => jwt.Subject;

    // ── Who may call ────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheThreeActions_Are401SignedOut_ListenerAndAbove_AndNameNoUser()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, DeleteUrl, null, new DeleteMyAccountRequest("x"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, ChangeEmailUrl, null, new RequestChangeEmailRequest("x", "a@b.test"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, SetPasswordUrl, null, new SetPasswordRequest(NewPassword, "t"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        foreach (string url in new[] { DeleteUrl, ChangeEmailUrl, SetPasswordUrl })
        {
            RouteEndpoint endpoint = source.Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == url);
            endpoint.Metadata.GetMetadata<IAllowAnonymous>().Should().BeNull(url);
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).Should().Contain("ListenerAndAbove", url);
            endpoint.RoutePattern.Parameters.Should().BeEmpty(url);
        }
        RouteEndpoint setPassword = source.Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == SetPasswordUrl);
        setPassword.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("auth");
    }

    // ── Delete, without a password: Google re-sign-in (AS3, AS5) ────────────────

    [Fact]
    public async Task APasswordlessAccount_DeletesWithAFreshGoogleReSignIn_AndTheAuditRowRecordsGoogle()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string idToken = await FreshGoogleTokenAsync(client, account, "delete-account");

        HttpResponseMessage response = await DeleteAsync(client, account, new DeleteMyAccountRequest(null, idToken));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
        AuditLogEntry audit = (await AuditAsync(account)).Single();
        (audit.Action, audit.ActorUserId, audit.ActorRole, audit.TargetType).Should().Be(("account.deleted", account.Id, "listener", "User"));
        MethodOf(audit).Should().Be("google");
        audit.Metadata.Should().NotContain(idToken).And.NotContain(account.Email).And.NotContain(account.Sub);
    }

    public static TheoryData<string> As3Failures => new()
    {
        "unverified", "stale", "from-the-future", "no-iat", "no-nonce", "unknown-nonce", "other-action-nonce",
        "other-users-nonce", "other-google-account", "not-a-token",
    };

    [Theory]
    [MemberData(nameof(As3Failures))]
    public async Task EachWayAGoogleProofCanFail_Is422_WithTheSameMessage_AndDeletesNothing(string failure)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        Account other = await GoogleAccountAsync(host);
        string nonce = await NonceAsync(client, account, "delete-account");
        string idToken = failure switch
        {
            "unverified" => GoogleToken(account, nonce, verified: false),
            "stale" => GoogleToken(account, nonce, age: TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1)),
            "from-the-future" => GoogleToken(account, nonce, age: -TimeSpan.FromMinutes(2)),
            "no-iat" => GoogleToken(account, nonce, noIat: true),
            "no-nonce" => GoogleToken(account, null),
            "unknown-nonce" => GoogleToken(account, "a-nonce-this-app-never-issued"),
            "other-action-nonce" => GoogleToken(account, await NonceAsync(client, account, "change-email")),
            "other-users-nonce" => GoogleToken(account, await NonceAsync(client, other, "delete-account")),
            "other-google-account" => GoogleToken(account, nonce, sub: NewSub()),
            _ => "not-a-token",
        };

        HttpResponseMessage response = await DeleteAsync(client, account, new DeleteMyAccountRequest(null, idToken));

        await ShouldBe422Async(response, GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
        (await AuditAsync(account)).Should().BeEmpty();

        // The refusal didn't use up the nonce: the account's real re-sign-in with it still goes through.
        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, GoogleToken(account, nonce)))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // PD117 (AD1): with no Google login stored yet, the email is all that ties a Google account to this one.
    [Fact]
    public async Task AnAccountWithNoStoredGoogleLogin_NeedsTheEmailMatch_AndARefusalStoresNoLogin()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await UnlinkedGoogleAccountAsync(host);
        string nonce = await NonceAsync(client, account, "delete-account");

        HttpResponseMessage refused = await DeleteAsync(
            client, account, new DeleteMyAccountRequest(null, GoogleToken(account, nonce, email: AccountApiHost.NewEmail())));

        await ShouldBe422Async(refused, GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
        (await AccountApiHost.LoginsAsync(host, account.Id)).Should().BeEmpty();

        // The same Google account with the account's own address holds, with the nonce the refusal left unused.
        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, GoogleToken(account, nonce)))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
    }

    [Fact]
    public async Task AGoogleToken_ThatAlreadyConfirmedSomething_IsRefusedTheSecondTime()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string idToken = await FreshGoogleTokenAsync(client, account, "change-email");
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), idToken)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        HttpResponseMessage replay = await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), idToken));

        await ShouldBe422Async(replay, GenericFailure);
    }

    [Fact]
    public async Task AnotherAccountsGoogleToken_CannotDeleteThisAccount()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account victim = await GoogleAccountAsync(host);
        Account attacker = await GoogleAccountAsync(host);
        // The attacker's own, perfectly valid, Google re-sign-in, started with a nonce the victim's session was given.
        string idToken = GoogleToken(attacker, await NonceAsync(client, victim, "delete-account"));

        await ShouldBe422Async(await DeleteAsync(client, victim, new DeleteMyAccountRequest(null, idToken)), GenericFailure);

        (await ExistsAsync(victim)).Should().BeTrue();
        (await ExistsAsync(attacker)).Should().BeTrue();
    }

    // ── Delete, without a password: the emailed link (AS4, AS5) ─────────────────

    [Fact]
    public async Task APasswordlessAccount_DeletesWithTheEmailedLink_AndTheAuditRowRecordsEmailLink()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, account, "delete-account");

        HttpResponseMessage response = await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, token));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
        AuditLogEntry audit = (await AuditAsync(account)).Single();
        (audit.Action, MethodOf(audit)).Should().Be(("account.deleted", "email-link"));
    }

    [Fact]
    public async Task AnAppleOnlyAccount_DeletesWithTheEmailedLink()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Account account = new(await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "apple", NewSub()), email, NewSub());

        string token = await LinkTokenAsync(host, client, account, "delete-account");

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, token))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
    }

    [Fact]
    public async Task AnEmailedLink_WorksOnce_TheSecondUseIs422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, account, "change-email");
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), null, token)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        HttpResponseMessage second = await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), null, token));

        await ShouldBe422Async(second, GenericFailure);
    }

    [Fact]
    public async Task AnExpiredLink_Is422_AndDeletesNothing()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, account, "delete-account");

        _clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1));

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, token)), GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
    }

    [Fact]
    public async Task ALinkAt29Minutes_StillWorks()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, account, "delete-account");

        _clock.Advance(TimeSpan.FromMinutes(29));

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, token))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AnotherSignedInUser_WithSomeonesLink_Gets404_DeletesNobody_AndTheLinkStillWorksForItsOwner()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account owner = await GoogleAccountAsync(host);
        Account other = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, owner, "delete-account");

        HttpResponseMessage response = await DeleteAsync(client, other, new DeleteMyAccountRequest(null, null, token));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ExistsAsync(other)).Should().BeTrue();
        (await ExistsAsync(owner)).Should().BeTrue();
        (await DeleteAsync(client, owner, new DeleteMyAccountRequest(null, null, token))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(owner)).Should().BeFalse();
        (await ExistsAsync(other)).Should().BeTrue();
    }

    [Theory]
    [InlineData("change-email")]
    [InlineData("set-password")]
    public async Task ALinkForAnotherAction_CannotDeleteTheAccount(string action)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, account, action);

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, token)), GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("payload")]
    public async Task ATamperedLink_Is422(string part)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string[] parts = (await LinkTokenAsync(host, client, account, "delete-account")).Split('.');
        static string Flip(string s) => (s[0] == 'A' ? 'B' : 'A') + s[1..];
        string tampered = part == "signature" ? $"{parts[0]}.{Flip(parts[1])}" : $"{Flip(parts[0])}.{parts[1]}";

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, tampered)), GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
    }

    [Fact]
    public async Task APasswordlessAccount_ThatSendsAPassword_Is422_WithTheSameMessage()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(AccountApiHost.Password)), GenericFailure);
        (await ExistsAsync(account)).Should().BeTrue();
    }

    // ── Accounts with a password: unchanged (AS2) ───────────────────────────────

    [Fact]
    public async Task AnAccountWithAPassword_DeletesWithItsPassword_AsBefore_AndTheAuditRowRecordsPassword()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest("Wrong-passw0rd")), DeleteMyAccountHandler.WrongPasswordMessage);
        (await ExistsAsync(account)).Should().BeTrue();

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(AccountApiHost.Password))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
        MethodOf((await AuditAsync(account)).Single()).Should().Be("password");
    }

    [Fact]
    public async Task AnAccountWithAPassword_CannotConfirmWithGoogleOrALink_EvenWhenTheyAreGenuine()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        string idToken = await FreshGoogleTokenAsync(client, account, "delete-account");
        string linkToken;
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
        {
            // No mail goes to an account with a password, so a genuine link is made directly.
            linkToken = await scope.ServiceProvider.GetRequiredService<IReauthProofService>().IssueActionLinkAsync(account.Id, "delete-account", default);
        }
        string newEmail = AccountApiHost.NewEmail();

        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, idToken)), AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, linkToken)), AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, idToken)), AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, null, linkToken)), AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, idToken)), SetPasswordHandler.AlreadyHasPasswordMessage);

        (await ExistsAsync(account)).Should().BeTrue();
        host.Services.GetRequiredService<CapturingNotificationService>().Emails.Should().BeEmpty();
        (await AuditAsync(account)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnAccountWithAPassword_ChangesItsEmailWithItsPassword_AsBefore()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        string newEmail = AccountApiHost.NewEmail();

        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest("Wrong-passw0rd", newEmail)), "Incorrect password.");
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(AccountApiHost.Password, newEmail))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ConfirmNewEmailAsync(host, client, newEmail);
        (await EmailOfAsync(host, account)).Should().Be(newEmail);
        AuditLogEntry audit = (await AuditAsync(account)).Single();
        (audit.Action, MethodOf(audit)).Should().Be(("account.email_change_requested", "password"));
    }

    // ── Exactly one confirmation (validators) ───────────────────────────────────

    [Fact]
    public async Task NoConfirmation_OrSeveral_Is422_OnEachAction()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string idToken = await FreshGoogleTokenAsync(client, account, "delete-account");
        string link = await LinkTokenAsync(host, client, account, "delete-account");

        foreach (DeleteMyAccountRequest request in new[]
        {
            new DeleteMyAccountRequest(null), new DeleteMyAccountRequest(""), new DeleteMyAccountRequest(null, idToken, link),
            new DeleteMyAccountRequest("pw", idToken), new DeleteMyAccountRequest("pw", null, link),
        })
        {
            (await DeleteAsync(client, account, request)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        }
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail()))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), idToken, link))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, idToken, link))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Refused by the validator: nothing happened, and both proofs are still unused.
        (await ExistsAsync(account)).Should().BeTrue();
        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, link))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── Change email, without a password (AS6, PD112) ───────────────────────────

    [Theory]
    [InlineData(true, "google")]
    [InlineData(false, "email-link")]
    public async Task APasswordlessAccount_ChangesItsEmail_AndStillSignsInWithTheSameGoogleAccount(bool withGoogle, string method)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string newEmail = AccountApiHost.NewEmail();
        RequestChangeEmailRequest request = withGoogle
            ? new RequestChangeEmailRequest(null, newEmail, await FreshGoogleTokenAsync(client, account, "change-email"))
            : new RequestChangeEmailRequest(null, newEmail, null, await LinkTokenAsync(host, client, account, "change-email"));

        HttpResponseMessage response = await ChangeEmailAsync(client, account, request);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        // Nothing changes until the new address confirms.
        (await EmailOfAsync(host, account)).Should().Be(account.Email);
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();
        mail.Emails.Should().ContainSingle(m => m.To == newEmail && m.Subject == "Confirm your new SynthCrate email");
        AuditLogEntry audit = (await AuditAsync(account)).Single();
        (audit.Action, MethodOf(audit)).Should().Be(("account.email_change_requested", method));
        audit.Metadata.Should().NotContain(newEmail).And.NotContain(account.Email);

        await ConfirmNewEmailAsync(host, client, newEmail);
        (await EmailOfAsync(host, account)).Should().Be(newEmail);

        // PD112: Google still says the old address; the account is found by its Google account id.
        JwtSecurityToken jwt = await SignInWithGoogleAsync(client, account.Email, account.Sub);
        SubjectOf(jwt).Should().Be(account.Id.ToString());
        jwt.Claims.Single(c => c.Type == "email").Value.Should().Be(newEmail);
        jwt.Claims.Should().NotContain(c => c.Value == account.Email);
        (await AccountApiHost.LoginsAsync(host, account.Id)).Should().ContainSingle(l => l.LoginProvider == "google" && l.ProviderKey == account.Sub);
    }

    // PD117 (AD1): Google goes on sending the address the account had; the stored Google account id says who it is.
    [Theory]
    [InlineData("delete-account")]
    [InlineData("change-email")]
    [InlineData("set-password")]
    public async Task AfterItsEmailChanged_AGoogleAccount_StillConfirmsWithTheSameGoogleAccount(string action)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string movedTo = AccountApiHost.NewEmail();
        string link = await LinkTokenAsync(host, client, account, "change-email");
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, movedTo, null, link))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ConfirmNewEmailAsync(host, client, movedTo);
        (await EmailOfAsync(host, account)).Should().Be(movedTo);

        // Another Google account is refused, even one that carries the account's new address.
        string nonce = await NonceAsync(client, account, action);
        string strangersToken = GoogleToken(account, nonce, email: movedTo, sub: NewSub());
        HttpResponseMessage refused = action switch
        {
            "delete-account" => await DeleteAsync(client, account, new DeleteMyAccountRequest(null, strangersToken)),
            "change-email" => await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), strangersToken)),
            _ => await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, strangersToken)),
        };
        await ShouldBe422Async(refused, GenericFailure);

        // The account's own Google account holds, though its token still says the old address (account.Email).
        string ownToken = GoogleToken(account, nonce);
        HttpResponseMessage response = action switch
        {
            "delete-account" => await DeleteAsync(client, account, new DeleteMyAccountRequest(null, ownToken)),
            "change-email" => await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), ownToken)),
            _ => await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, ownToken)),
        };

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().Be(action != "delete-account");
        if (action == "set-password") (await HasPasswordAsync(host, account)).Should().BeTrue();
        string expectedAudit = action switch
        {
            "delete-account" => "account.deleted",
            "change-email" => "account.email_change_requested",
            _ => "account.password_set",
        };
        AuditLogEntry audit = (await AuditAsync(account)).Last();
        (audit.Action, MethodOf(audit)).Should().Be((expectedAudit, "google"));
        // Still one Google login, the same one.
        if (action != "delete-account")
            (await AccountApiHost.LoginsAsync(host, account.Id)).Should().ContainSingle(l => l.LoginProvider == "google" && l.ProviderKey == account.Sub);
    }

    [Fact]
    public async Task ChangeEmail_WithARefusedProof_SendsNothing_AndChangesNothing()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string newEmail = AccountApiHost.NewEmail();
        string staleToken = GoogleToken(account, await NonceAsync(client, account, "change-email"), age: TimeSpan.FromMinutes(6));
        string deleteLink = await LinkTokenAsync(host, client, account, "delete-account");
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();
        int sentBefore = mail.Emails.Count;

        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, staleToken)), GenericFailure);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, null, deleteLink)), GenericFailure);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(AccountApiHost.Password, newEmail)), GenericFailure);

        mail.Emails.Should().HaveCount(sentBefore);
        (await EmailOfAsync(host, account)).Should().Be(account.Email);
        (await AuditAsync(account)).Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeEmail_ToAnAddressAnotherAccountHas_Is409_OnlyAfterTheProofHeld()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        Account taken = await GoogleAccountAsync(host);

        // A refused proof learns nothing about the address.
        await ShouldBe422Async(
            await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, taken.Email, GoogleToken(account, "never-issued"))), GenericFailure);

        HttpResponseMessage response = await ChangeEmailAsync(
            client, account, new RequestChangeEmailRequest(null, taken.Email, await FreshGoogleTokenAsync(client, account, "change-email")));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AnotherUsersLink_CannotChangeThisAccountsEmail()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account owner = await GoogleAccountAsync(host);
        Account other = await GoogleAccountAsync(host);
        string token = await LinkTokenAsync(host, client, owner, "change-email");

        HttpResponseMessage response = await ChangeEmailAsync(client, other, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), null, token));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await EmailOfAsync(host, other)).Should().Be(other.Email);
    }

    [Fact]
    public async Task AnAccountWithNoPasswordAndNoStoredLogin_ChangesItsEmailWithGoogle_WhichStoresTheLogin_ButNotByLink()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        // Signed up with Google before D51 and not signed in since: no Google login is stored for it yet.
        string email = AccountApiHost.NewEmail();
        Account account = new(await AccountApiHost.CreatePasswordlessAccountAsync(host, email), email, NewSub());
        string newEmail = AccountApiHost.NewEmail();

        // By link, the account would be left with no way to sign in once the address changed.
        string link = await LinkTokenAsync(host, client, account, "change-email");
        await ShouldBe422Async(
            await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, null, link)), RequestChangeEmailHandler.NoSignInMethodMessage);

        // With Google, the re-sign-in itself stores the login (AC3), so Google keeps working afterwards.
        string idToken = await FreshGoogleTokenAsync(client, account, "change-email");
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, idToken))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await AccountApiHost.LoginsAsync(host, account.Id)).Should().ContainSingle(l => l.LoginProvider == "google" && l.ProviderKey == account.Sub);

        await ConfirmNewEmailAsync(host, client, newEmail);
        SubjectOf(await SignInWithGoogleAsync(client, account.Email, account.Sub)).Should().Be(account.Id.ToString());

        // The link the first attempt was refused with was never used up: now that a Google login is stored, it confirms.
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), null, link)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── Set a password (PD113) ──────────────────────────────────────────────────

    [Theory]
    [InlineData(true, "google")]
    [InlineData(false, "email-link")]
    public async Task APasswordlessAccount_SetsAPassword_ThenSignsInWithIt_AndGoogleStillWorks(bool withGoogle, string method)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        SetPasswordRequest request = withGoogle
            ? new SetPasswordRequest(NewPassword, await FreshGoogleTokenAsync(client, account, "set-password"))
            : new SetPasswordRequest(NewPassword, null, await LinkTokenAsync(host, client, account, "set-password"));

        HttpResponseMessage response = await SetPasswordAsync(client, account, request);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        HttpResponseMessage signIn = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", null, new LoginRequest(account.Email, NewPassword));
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        SubjectOf(new JwtSecurityTokenHandler().ReadJwtToken((await signIn.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken)).Should().Be(account.Id.ToString());
        SubjectOf(await SignInWithGoogleAsync(client, account.Email, account.Sub)).Should().Be(account.Id.ToString());

        MyAccountResponse me = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, account.Jwt)).Content.ReadFromJsonAsync<MyAccountResponse>())!;
        me.HasPassword.Should().BeTrue();
        me.SignInMethods.Should().Equal("password", "google");

        AuditLogEntry audit = (await AuditAsync(account)).Single();
        (audit.Action, audit.TargetType, MethodOf(audit)).Should().Be(("account.password_set", "User", method));
        audit.Metadata.Should().NotContain(NewPassword);
    }

    [Fact]
    public async Task OnceAPasswordIsSet_TheAccountConfirmsWithIt_AndNoLongerWithGoogleOrALink()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string deleteLink = await LinkTokenAsync(host, client, account, "delete-account");
        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, await FreshGoogleTokenAsync(client, account, "set-password"))))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // A link mailed before the password existed, and a fresh Google re-sign-in: both refused now.
        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, deleteLink)), AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(
            await DeleteAsync(client, account, new DeleteMyAccountRequest(null, await FreshGoogleTokenAsync(client, account, "delete-account"))),
            AccountProofVerifier.PasswordRequiredMessage);
        await ShouldBe422Async(
            await SetPasswordAsync(client, account, new SetPasswordRequest("Another-Passw0rd", await FreshGoogleTokenAsync(client, account, "set-password"))),
            SetPasswordHandler.AlreadyHasPasswordMessage);

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(NewPassword))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ExistsAsync(account)).Should().BeFalse();
    }

    [Fact]
    public async Task SetPassword_WithARefusedProof_SetsNothing()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        Account other = await GoogleAccountAsync(host);
        string deleteLink = await LinkTokenAsync(host, client, account, "delete-account");
        string othersLink = await LinkTokenAsync(host, client, other, "set-password");

        await ShouldBe422Async(await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, GoogleToken(account, "never-issued"))), GenericFailure);
        await ShouldBe422Async(
            await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, GoogleToken(account, await NonceAsync(client, account, "delete-account")))),
            GenericFailure);
        await ShouldBe422Async(await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, null, deleteLink)), GenericFailure);
        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, null, othersLink))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await HasPasswordAsync(host, account)).Should().BeFalse();
        (await HasPasswordAsync(host, other)).Should().BeFalse();
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", null, new LoginRequest(account.Email, NewPassword)))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await AuditAsync(account)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("short1A")]
    [InlineData("nouppercase123")]
    [InlineData("NoDigitsAtAll")]
    [InlineData("")]
    public async Task SetPassword_AppliesThePasswordPolicy_AndARefusedPasswordDoesNotUseUpTheLink(string password)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string link = await LinkTokenAsync(host, client, account, "set-password");

        (await SetPasswordAsync(client, account, new SetPasswordRequest(password, null, link))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await HasPasswordAsync(host, account)).Should().BeFalse();

        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, null, link))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HasPasswordAsync(host, account)).Should().BeTrue();
    }

    // ── The lockout (AS10) ──────────────────────────────────────────────────────

    [Fact]
    public async Task FiveFailedConfirmations_LockTheThreeActionsFor15Minutes_With429_EvenForAProofThatHolds()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        Account bystander = await GoogleAccountAsync(host);
        string goodLink = await LinkTokenAsync(host, client, account, "delete-account");
        string goodToken = await FreshGoogleTokenAsync(client, account, "set-password");

        // Failures on any of the three actions count together.
        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, "not-a-token")), GenericFailure);
        await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, "not-a-link")), GenericFailure);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), "not-a-token")), GenericFailure);
        await ShouldBe422Async(await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, null, "not-a-link")), GenericFailure);
        await ShouldBe422Async(await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, "not-a-token")), GenericFailure);

        HttpResponseMessage delete = await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, goodLink));
        HttpResponseMessage changeEmail = await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, AccountApiHost.NewEmail(), null, goodLink));
        HttpResponseMessage setPassword = await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, goodToken));

        foreach (HttpResponseMessage response in new[] { delete, changeEmail, setPassword })
        {
            response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("code").GetString().Should().Be("TOO_MANY_ATTEMPTS");
            body.RootElement.GetProperty("message").GetString().Should().Be("Too many attempts. Try again in 15 minutes.");
            int.Parse(response.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture).Should().BeInRange(840, 900);
        }
        (await ExistsAsync(account)).Should().BeTrue();
        (await HasPasswordAsync(host, account)).Should().BeFalse();

        // Per user: someone else confirms as usual.
        string theirLink = await LinkTokenAsync(host, client, bystander, "delete-account");
        (await DeleteAsync(client, bystander, new DeleteMyAccountRequest(null, null, theirLink))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task FourFailures_ThenAProofThatHolds_GoesThrough()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        string link = await LinkTokenAsync(host, client, account, "delete-account");
        for (int i = 0; i < 4; i++)
            await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, "not-a-link")), GenericFailure);

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(null, null, link))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AnAccountWithAPassword_ThatSendsGoogleProofs_IsNotLockedOut_ItConfirmsWithItsPassword()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await PasswordAccountAsync(host);
        for (int i = 0; i < 6; i++)
            await ShouldBe422Async(await DeleteAsync(client, account, new DeleteMyAccountRequest(null, "not-a-token")), AccountProofVerifier.PasswordRequiredMessage);

        (await DeleteAsync(client, account, new DeleteMyAccountRequest(AccountApiHost.Password))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── Logs (AS9) ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task NoLogLine_CarriesAnEmail_AToken_ANonce_APassword_OrAGoogleAccountId()
    {
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();
        Account account = await GoogleAccountAsync(host);
        Account other = await GoogleAccountAsync(host);
        string newEmail = AccountApiHost.NewEmail();
        List<string> secrets = [account.Email, account.Sub, other.Email, newEmail, NewPassword];

        // Refusals of every kind, then each action going through.
        string nonce = await NonceAsync(client, account, "change-email");
        string unverifiedToken = GoogleToken(account, nonce, email: other.Email, verified: false);
        string otherSubToken = GoogleToken(account, nonce, sub: NewSub());
        string othersLink = await LinkTokenAsync(host, client, other, "change-email");
        secrets.AddRange([nonce, unverifiedToken, otherSubToken, othersLink]);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, unverifiedToken)), GenericFailure);
        await ShouldBe422Async(await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, otherSubToken)), GenericFailure);
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, null, othersLink))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        string changeToken = GoogleToken(account, nonce);
        (await ChangeEmailAsync(client, account, new RequestChangeEmailRequest(null, newEmail, changeToken))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        string setLink = await LinkTokenAsync(host, client, account, "set-password");
        (await SetPasswordAsync(client, account, new SetPasswordRequest(NewPassword, null, setLink))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        string othersDeleteNonce = await NonceAsync(client, other, "delete-account");
        string deleteToken = GoogleToken(other, othersDeleteNonce);
        (await DeleteAsync(client, other, new DeleteMyAccountRequest(null, deleteToken))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        secrets.AddRange([changeToken, setLink, othersDeleteNonce, deleteToken]);

        IReadOnlyList<string> lines = logs.Lines;
        foreach (string url in new[] { ChangeEmailUrl, SetPasswordUrl, DeleteUrl, LinksUrl, NonceUrl })
            lines.Should().Contain(l => l.StartsWith("HTTP \"POST\"", StringComparison.Ordinal) && l.Contains(url), "the request log is on");
        lines.Should().Contain(l => l.Contains("was not confirmed") && l.Contains(account.Id.ToString()) && l.Contains("change-email"),
            "a refusal is logged with the user id and the action");
        foreach (string secret in secrets)
            lines.Should().NotContain(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }
}
