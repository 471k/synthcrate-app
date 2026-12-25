using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;
using static SynthCrate.IntegrationTests.Infrastructure.SessionHttp;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68 phase C (SE7, SE8): somebody signs up with an address that isn't theirs and never confirms it; then the address's
/// owner signs in with Google or Apple. The account becomes the owner's, and nothing the other person holds still works.
/// A confirmed account links as before.
/// </summary>
[Collection("Database")]
public class AccountTakeOverTests(DatabaseFixture fixture)
{
    private const string OAuthLoginUrl = "/api/v1/auth/oauth/login";
    private const string OAuthRegisterUrl = "/api/v1/auth/oauth/register";
    private const string TakenOverAction = "account.taken_over_by_verified_email";

    private readonly FakeOAuthTokenValidator _validator = new();

    private Task<IHost> StartAsync(Action<IServiceCollection>? more = null, Action<IApplicationBuilder>? pipeline = null) =>
        AccountApiHost.StartAsync(
            fixture,
            e =>
            {
                e.MapAuthEndpoints();
                e.MapAccountEndpoints();
            },
            _validator, more, pipeline);

    private static string NewSub() => $"sub-{Guid.NewGuid():N}";

    private string Token(string email, string sub) => _validator.TokenFor(new OAuthUserInfo(email, sub, "Gia", true, DateTime.UtcNow, null));

    private static Task<HttpResponseMessage> OAuthSignInAsync(HttpClient client, string idToken, string provider) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, OAuthLoginUrl, null, new OAuthLoginRequest(provider, idToken));

    private async Task<IdentityUser> UserAsync(Guid userId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId.ToString());
    }

    private async Task<List<AuditLogEntry>> AuditAsync(Guid userId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.AuditLogEntries.AsNoTracking().Where(a => a.TargetId == userId).ToListAsync();
    }

    private static IReadOnlyList<CapturingNotificationService.SentEmail> MailTo(IHost host, string email) =>
        host.Services.GetRequiredService<CapturingNotificationService>().Emails.Where(m => m.To == email).ToList();

    [Theory]
    [InlineData("google", "Google")]
    [InlineData("apple", "Apple")]
    public async Task AnUnconfirmedAccount_BecomesTheAddressOwners_AndNothingOlderStillWorks(string provider, string providerName)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        AuthResponse oldSession = await SignInAsync(client, email);
        string oldResetToken = await ResetTokenAsync(host, email);
        string sub = NewSub();

        HttpResponseMessage response = await OAuthSignInAsync(client, Token(email, sub), provider);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeOpenAsync(client, (await response.Content.ReadFromJsonAsync<AuthResponse>())!);

        // The old password, the old session and an earlier reset link are all refused.
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, LoginUrl, null, new LoginRequest(email, AccountApiHost.Password)))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await ShouldBeOverAsync(client, oldSession);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/reset-password", null, new ResetPasswordRequest(email, oldResetToken, "Another-Passw0rd")))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        IdentityUser user = await UserAsync(userId);
        user.EmailConfirmed.Should().BeTrue();
        user.PasswordHash.Should().BeNull();
        (await AccountApiHost.LoginsAsync(host, userId)).Should().ContainSingle()
            .Which.Should().Match<UserLoginInfo>(l => l.LoginProvider == provider && l.ProviderKey == sub);
        AuditLogEntry audit = (await AuditAsync(userId)).Should().ContainSingle().Subject;
        audit.Action.Should().Be(TakenOverAction);
        audit.Metadata.Should().Contain(provider).And.NotContain(sub).And.NotContain(email);
        CapturingNotificationService.SentEmail notice = MailTo(host, email).Should().ContainSingle().Subject;
        notice.Subject.Should().Be(AccountNotices.TakenOverSubject);
        notice.Body.Should().Contain(providerName).And.Contain("password").And.NotContain("href").And.NotContain(sub);

        // The next sign-in finds the stored login and says nothing more.
        (await OAuthSignInAsync(client, Token(email, sub), provider)).StatusCode.Should().Be(HttpStatusCode.OK);
        MailTo(host, email).Should().ContainSingle();
        (await AuditAsync(userId)).Should().ContainSingle();
    }

    [Fact]
    public async Task ATakeOver_RemovesTheOtherProvidersLogin()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        string appleSub = NewSub();
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IIdentityService>().AddLoginAsync(userId, "apple", appleSub, default);

        (await OAuthSignInAsync(client, Token(email, NewSub()), "google")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await AccountApiHost.LoginsAsync(host, userId)).Should().ContainSingle().Which.LoginProvider.Should().Be("google");
    }

    [Fact]
    public async Task ATakeOver_KeepsTheCreatorProfile()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email, "creator");
        Artist profile = await CatalogSeed.ArtistAsync(fixture, userId);

        (await OAuthSignInAsync(client, Token(email, NewSub()), "google")).StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Artists.SingleAsync(a => a.Id == profile.Id)).UserId.Should().Be(userId);
    }

    [Fact]
    public async Task AConfirmedAccount_KeepsItsPasswordAndSessions_AndIsToldGoogleWasAdded()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        await AccountApiHost.ConfirmEmailAsync(host, userId);
        AuthResponse session = await SignInAsync(client, email);
        string sub = NewSub();

        (await OAuthSignInAsync(client, Token(email, sub), "google")).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeOpenAsync(client, session);
        await SignInAsync(client, email);
        (await AuditAsync(userId)).Should().BeEmpty();
        CapturingNotificationService.SentEmail notice = MailTo(host, email).Should().ContainSingle().Subject;
        notice.Subject.Should().Be("Google was added to your SynthCrate account");
        notice.Body.Should().NotContain("href").And.NotContain(sub);

        // A second Google sign-in sends nothing.
        (await OAuthSignInAsync(client, Token(email, sub), "google")).StatusCode.Should().Be(HttpStatusCode.OK);
        MailTo(host, email).Should().ContainSingle();
    }

    [Fact]
    public async Task ALockedOutUnconfirmedAccount_IsRefused_BeforeAnythingChanges()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IIdentityService>().DisableLoginAsync(userId, default);
        IdentityUser before = await UserAsync(userId);

        (await OAuthSignInAsync(client, Token(email, NewSub()), "google")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        IdentityUser after = await UserAsync(userId);
        after.Should().BeEquivalentTo(before);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().BeEmpty();
        MailTo(host, email).Should().BeEmpty();
    }

    [Fact]
    public async Task AFailureInTheMiddle_ChangesNothing()
    {
        using IHost host = await StartAsync(services => services.AddScoped<IUserSessionService, SessionsThatCannotEnd>());
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);
        IdentityUser before = await UserAsync(userId);

        (await OAuthSignInAsync(client, Token(email, NewSub()), "google")).StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        (await UserAsync(userId)).Should().BeEquivalentTo(before);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().BeEmpty();
        (await AuditAsync(userId)).Should().BeEmpty();
        MailTo(host, email).Should().BeEmpty();
        await SignInAsync(client, email);
    }

    /// <summary>The real service, except that ending every session fails: the last database step of a take-over.</summary>
    private sealed class SessionsThatCannotEnd(
        SynthCrate.Application.Persistence.IAppDbContext db, IEndedSessionMarks marks, IClientDevice device,
        Microsoft.Extensions.Configuration.IConfiguration configuration, TimeProvider clock,
        Microsoft.Extensions.Logging.ILogger<UserSessionService> logger) : IUserSessionService
    {
        private readonly UserSessionService _real = new(db, marks, device, configuration, clock, logger);

        public Task<StartedSession> StartAsync(Guid userId, CancellationToken ct) => _real.StartAsync(userId, ct);
        public Task<RenewedSession?> RenewAsync(string refreshToken, CancellationToken ct) => _real.RenewAsync(refreshToken, ct);
        public Task SignOutAsync(string refreshToken, CancellationToken ct) => _real.SignOutAsync(refreshToken, ct);
        public Task<bool> EndAsync(Guid userId, Guid sessionId, SessionEndReason reason, CancellationToken ct) =>
            _real.EndAsync(userId, sessionId, reason, ct);
        public Task EndAllAsync(Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct) =>
            throw new InvalidOperationException("The database went away.");
        public Task<IReadOnlyList<Guid>> EndAllInTransactionAsync(
            Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct) =>
            throw new InvalidOperationException("The database went away.");
        public Task StopAccessTokensAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct) =>
            _real.StopAccessTokensAsync(sessionIds, ct);
    }

    [Fact]
    public async Task NoLogLine_HoldsTheAddress_TheToken_OrTheProvidersId()
    {
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);
        string sub = NewSub();
        string token = Token(email, sub);

        (await OAuthSignInAsync(client, token, "google")).StatusCode.Should().Be(HttpStatusCode.OK);

        logs.Lines.Should().NotBeEmpty();
        logs.Lines.Should().NotContain(l => l.Contains(email) || l.Contains(sub) || l.Contains(token));
    }

    [Fact]
    public async Task SignUp_WithAnAddressThatHasAnAccount_SaysSo_WithoutRepeatingTheAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email);

        HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, OAuthRegisterUrl, null, new RegisterOAuthUserRequest("google", Token(email, NewSub()), "listener"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(RegisterOAuthUserHandler.AlreadyRegisteredMessage);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().BeEmpty();
    }
}
