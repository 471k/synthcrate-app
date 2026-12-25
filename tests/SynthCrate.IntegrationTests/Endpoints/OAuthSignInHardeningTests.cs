using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D51 P1 (AS1, PD112, AC3): Google and Apple sign-in on a real Identity store. The token's email counts only when
/// the provider verified it; an account is found by its stored provider login first, then by the verified email
/// (which stores the login); an account linked to another provider account is refused; no log line carries the
/// email, the token or the provider's account id.
/// </summary>
[Collection("Database")]
public class OAuthSignInHardeningTests(DatabaseFixture fixture)
{
    private const string LoginUrl = "/api/v1/auth/oauth/login";
    private const string RegisterUrl = "/api/v1/auth/oauth/register";

    private readonly FakeOAuthTokenValidator _validator = new();

    private Task<IHost> StartAsync(Action<IServiceCollection>? more = null, Action<IApplicationBuilder>? pipeline = null) =>
        AccountApiHost.StartAsync(fixture, e => e.MapAuthEndpoints(), _validator, more, pipeline);

    private static string NewSub() => $"sub-{Guid.NewGuid():N}";

    private string Token(string email, string sub, bool verified = true) =>
        _validator.TokenFor(new OAuthUserInfo(email, sub, "Gia", verified, DateTime.UtcNow, null));

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string idToken, string provider = "google") =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, LoginUrl, null, new OAuthLoginRequest(provider, idToken));

    private static Task<HttpResponseMessage> SignUpAsync(HttpClient client, string idToken, string provider = "google") =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, RegisterUrl, null, new RegisterOAuthUserRequest(provider, idToken, "listener"));

    private async Task<bool> AccountExistsAsync(string email)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Users.AnyAsync(u => u.Email == email);
    }

    // ── AS1: email_verified ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public async Task SignIn_WithAnUnverifiedEmail_Is422_AndLinksNothing(string provider)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);

        HttpResponseMessage response = await SignInAsync(client, Token(email, NewSub(), verified: false), provider);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(OAuthLoginHandler.GenericFailureMessage);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public async Task SignUp_WithAnUnverifiedEmail_Is422_AndCreatesNoAccount(string provider)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        await AccountApiHost.EnsureRolesAsync(host);
        string email = AccountApiHost.NewEmail();

        HttpResponseMessage response = await SignUpAsync(client, Token(email, NewSub(), verified: false), provider);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(OAuthLoginHandler.GenericFailureMessage);
        (await AccountExistsAsync(email)).Should().BeFalse();
    }

    // ── PD112: the provider's account id is stored and used first ───────────────

    [Fact]
    public async Task SignUp_StoresTheGoogleLogin_AndSignInThenWorks()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        await AccountApiHost.EnsureRolesAsync(host);
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();

        (await SignUpAsync(client, Token(email, sub))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await using AppDbContext db = fixture.CreateDbContext();
        IdentityUser user = await db.Users.SingleAsync(u => u.Email == email);
        user.PasswordHash.Should().BeNull();
        IReadOnlyList<UserLoginInfo> logins = await AccountApiHost.LoginsAsync(host, Guid.Parse(user.Id));
        logins.Should().ContainSingle().Which.Should().Match<UserLoginInfo>(l => l.LoginProvider == "google" && l.ProviderKey == sub);
        (await SignInAsync(client, Token(email, sub))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FirstGoogleSignIn_OfAnExistingEmailAccount_LinksIt()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        string sub = NewSub();

        HttpResponseMessage response = await SignInAsync(client, Token(email, sub));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        IReadOnlyList<UserLoginInfo> logins = await AccountApiHost.LoginsAsync(host, userId);
        logins.Should().ContainSingle().Which.Should().Match<UserLoginInfo>(l => l.LoginProvider == "google" && l.ProviderKey == sub);

        // A second sign-in finds the stored login and adds nothing.
        (await SignInAsync(client, Token(email, sub))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().HaveCount(1);
    }

    [Fact]
    public async Task SignInBySub_StillWorks_AfterTheAccountsEmailChanged()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string googleEmail = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, googleEmail, "google", sub);
        string newEmail = AccountApiHost.NewEmail();
        await AccountApiHost.SetEmailAsync(host, userId, newEmail);

        // Google still sends the address it knows; the account now has another one.
        HttpResponseMessage response = await SignInAsync(client, Token(googleEmail, sub));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync();
        System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(body);
        System.IdentityModel.Tokens.Jwt.JwtSecurityToken jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(json.RootElement.GetProperty("accessToken").GetString());
        jwt.Subject.Should().Be(userId.ToString());
        jwt.Claims.Single(c => c.Type == "email").Value.Should().Be(newEmail);
        (await AccountExistsAsync(googleEmail)).Should().BeFalse("no second account is created for the old address");
    }

    [Fact]
    public async Task ADifferentGoogleAccount_ForAnAlreadyLinkedAccount_IsRefused_AndTheLinkStays()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        string linkedSub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", linkedSub);

        HttpResponseMessage response = await SignInAsync(client, Token(email, NewSub()));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(OAuthLoginHandler.GenericFailureMessage);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().ContainSingle().Which.ProviderKey.Should().Be(linkedSub);
        // The linked Google account still signs in.
        (await SignInAsync(client, Token(email, linkedSub))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AGoogleLogin_DoesNotStandInForApple_TheAppleLoginIsStoredBesideIt()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, email, "google", NewSub());
        string appleSub = NewSub();

        (await SignInAsync(client, Token(email, appleSub), "apple")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await AccountApiHost.LoginsAsync(host, userId)).Select(l => l.LoginProvider).Should().BeEquivalentTo("google", "apple");
    }

    [Fact]
    public async Task SignUp_WithAGoogleAccountThatAlreadyHasAnAccount_Is422_AndCreatesNoSecondAccount()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string googleEmail = AccountApiHost.NewEmail();
        string sub = NewSub();
        Guid userId = await AccountApiHost.CreatePasswordlessAccountAsync(host, googleEmail, "google", sub);
        await AccountApiHost.SetEmailAsync(host, userId, AccountApiHost.NewEmail());

        HttpResponseMessage response = await SignUpAsync(client, Token(googleEmail, sub));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(RegisterOAuthUserHandler.AlreadyRegisteredMessage);
        (await AccountExistsAsync(googleEmail)).Should().BeFalse();
    }

    [Fact]
    public async Task SignIn_WithNoAccount_KeepsItsMessage()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SignInAsync(client, Token(AccountApiHost.NewEmail(), NewSub()));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(OAuthLoginHandler.NoAccountMessage);
    }

    // ── Logs: the user id only ──────────────────────────────────────────────────

    [Fact]
    public async Task NoLogLine_CarriesTheEmail_TheToken_OrTheProviderAccountId()
    {
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();
        await AccountApiHost.EnsureRolesAsync(host);

        // Every path: sign-up, sign-in by email (links), sign-in by sub, unverified, and a different account (refused, logged).
        string email = AccountApiHost.NewEmail();
        string sub = NewSub();
        string otherSub = NewSub();
        string[] tokens =
        [
            Token(email, sub), Token(email, sub), Token(email, sub, verified: false), Token(email, otherSub),
        ];
        (await SignUpAsync(client, tokens[0])).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SignInAsync(client, tokens[1])).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SignInAsync(client, tokens[2])).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await SignInAsync(client, tokens[3])).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        string linkEmail = AccountApiHost.NewEmail();
        string linkSub = NewSub();
        await AccountApiHost.CreatePasswordAccountAsync(host, linkEmail);
        string linkToken = Token(linkEmail, linkSub);
        (await SignInAsync(client, linkToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        IReadOnlyList<string> lines = logs.Lines;
        lines.Should().Contain(l => l.StartsWith("HTTP \"POST\"", StringComparison.Ordinal) && l.Contains(LoginUrl), "the request log runs");
        lines.Should().Contain(l => l.Contains("linked to another"), "the refusal is logged");
        string[] secrets = [email, linkEmail, sub, otherSub, linkSub, .. tokens, linkToken];
        foreach (string secret in secrets)
            lines.Should().NotContain(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }

    // ── D68 (SE13): sign-up from the pages ──────────────────────────────────────

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using System.Text.Json.JsonDocument body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("code", out System.Text.Json.JsonElement code) ? code.GetString() : null;
    }

    [Fact]
    public async Task AnUnknownAddress_HasTheNoAccountCode_AndOneTokenThenSignsUpAndIn()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        await AccountApiHost.EnsureRolesAsync(host);
        string token = Token(AccountApiHost.NewEmail(), NewSub());

        HttpResponseMessage refused = await SignInAsync(client, token);
        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(refused)).Should().Be("NO_ACCOUNT");
        (await ApiTestHost.ReadMessageAsync(refused)).Should().Be(OAuthLoginHandler.NoAccountMessage);

        (await SignUpAsync(client, token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SignInAsync(client, token)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage again = await SignUpAsync(client, token);
        again.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(again)).Should().Be("ALREADY_REGISTERED");
    }

    [Fact]
    public async Task ABlockedAccount_GetsTheSameSentence_WithoutTheCode()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IIdentityService>().DisableLoginAsync(userId, default);

        HttpResponseMessage response = await SignInAsync(client, Token(email, NewSub()));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(OAuthLoginHandler.NoAccountMessage);
        (await CodeAsync(response)).Should().BeNull();
    }
}
