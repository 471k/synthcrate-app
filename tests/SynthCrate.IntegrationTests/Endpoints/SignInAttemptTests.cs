using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;
using static SynthCrate.IntegrationTests.Infrastructure.SessionHttp;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68 phase D (SE10) over HTTP on a real database and Redis: wrong passwords count per account, 5 from one address or 20
/// from anywhere; the answers never tell whether the account exists; nothing but password sign-in stops.
/// </summary>
[Collection("Database")]
public class SignInAttemptTests(DatabaseFixture fixture, RedisContainerFixture redis) : IClassFixture<RedisContainerFixture>
{
    private const string AddressHeader = "X-Test-Address";
    private const string Wrong = "Wrong-Passw0rd";

    private readonly FakeOAuthTokenValidator _validator = new();

    private Task<IHost> StartAsync(Action<IServiceCollection>? more = null) =>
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
                services.AddOptions<SignInAttemptOptions>();
                services.AddScoped<IClientAddress, HttpClientAddress>();
                services.AddScoped<ISignInAttempts, SignInAttempts>();
                more?.Invoke(services);
            },
            // The address a proxy would have reported, before anything reads it.
            app => app.Use((context, next) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[AddressHeader], out IPAddress? address))
                    context.Connection.RemoteIpAddress = address;
                return next(context);
            }));

    /// <summary>A browser at this address.</summary>
    private static HttpClient From(IHost host, string address)
    {
        HttpClient client = host.GetTestServer().CreateClient();
        client.DefaultRequestHeaders.Add(AddressHeader, address);
        return client;
    }

    private static Task<HttpResponseMessage> TryAsync(HttpClient client, string email, string password = Wrong) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, LoginUrl, null, new LoginRequest(email, password));

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string email, string password = Wrong)
    {
        using HttpResponseMessage response = await TryAsync(client, email, password);
        return response.StatusCode;
    }

    private static async Task WrongAsync(HttpClient client, string email, int times)
    {
        for (int i = 0; i < times; i++)
            (await StatusAsync(client, email)).Should().Be(HttpStatusCode.UnprocessableEntity, $"try {i + 1} is still checked");
    }

    private static IReadOnlyList<CapturingNotificationService.SentEmail> MailTo(IHost host, string email) =>
        host.Services.GetRequiredService<CapturingNotificationService>().Emails.Where(m => m.To == email).ToList();

    [Fact]
    public async Task TheSixthTryFromOneAddress_Is429_TheSameForAKnownAndAnUnknownAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "203.0.113.7");
        string known = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, known);
        List<string> answers = [];

        foreach (string email in new[] { known, AccountApiHost.NewEmail() })
        {
            await WrongAsync(client, email, 5);
            using HttpResponseMessage sixth = await TryAsync(client, email);

            sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            sixth.Headers.RetryAfter!.Delta!.Value.TotalSeconds.Should().BeInRange(880, 900);
            answers.Add(await sixth.Content.ReadAsStringAsync());
        }

        answers[0].Should().Contain("TOO_MANY_ATTEMPTS").And.Contain("Too many wrong tries. Wait 15 minutes, or reset your password.");
        answers[1].Should().Be(answers[0]);
        MailTo(host, known).Should().BeEmpty();
    }

    [Fact]
    public async Task The21stTryFromManyAddresses_Is429_AndTheOwnerIsToldOnce()
    {
        using IHost host = await StartAsync();
        string email = AccountApiHost.NewEmail();
        string unknown = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);

        for (int i = 1; i <= 20; i++)
        {
            using HttpClient client = From(host, $"203.0.113.{i}");
            await WrongAsync(client, email, 1);
            await WrongAsync(client, unknown, 1);
        }

        using HttpClient another = From(host, "203.0.113.99");
        using HttpResponseMessage blocked = await TryAsync(another, email, AccountApiHost.Password);
        blocked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        blocked.Headers.RetryAfter!.Delta!.Value.TotalSeconds.Should().BeInRange(3400, 3600);
        (await StatusAsync(another, unknown)).Should().Be(HttpStatusCode.TooManyRequests);

        CapturingNotificationService.SentEmail notice = MailTo(host, email).Should().ContainSingle().Subject;
        notice.Subject.Should().Be(AccountNotices.SignInBlockedSubject);
        notice.Body.Should().Contain("Forgot password?").And.NotContain("href").And.NotContain("203.0.113");
        MailTo(host, unknown).Should().BeEmpty();
    }

    [Fact]
    public async Task TheRightPasswordIsRefusedWhileBlocked_AndWorksAfterAReset_OnEveryAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient laptop = From(host, "203.0.113.7");
        using HttpClient phone = From(host, "198.51.100.8");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);
        await WrongAsync(laptop, email, 5);
        (await StatusAsync(laptop, email, AccountApiHost.Password)).Should().Be(HttpStatusCode.TooManyRequests);

        // The reset happens on the phone; the laptop's count goes too.
        const string newPassword = "A-new-Passw0rd";
        (await ApiTestHost.SendAsync(phone, HttpMethod.Post, "/api/v1/auth/reset-password", null,
            new ResetPasswordRequest(email, await ResetTokenAsync(host, email), newPassword))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await SignInAsync(laptop, email, newPassword);
    }

    [Fact]
    public async Task WhileBlocked_GoogleAndOpenSessionsStillWork_AndSoDoesAnotherAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "203.0.113.7");
        using HttpClient elsewhere = From(host, "198.51.100.8");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);
        SynthCrate.Contracts.Responses.AuthResponse open = await SignInAsync(client, email);
        // Google's account id is stored before the wrong tries, so its sign-in changes nothing here.
        string sub = $"sub-{Guid.NewGuid():N}";
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
        {
            IIdentityService identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            await identity.AddLoginAsync((await identity.GetUserIdByEmailAsync(email, default))!.Value, "google", sub, default);
        }

        // Far more tries than the whole account takes: the blocked ones don't count against anybody else.
        for (int i = 0; i < 30; i++) await StatusAsync(client, email);

        await ShouldBeOpenAsync(client, open);
        string token = _validator.TokenFor(new OAuthUserInfo(email, sub, "Gia", true, DateTime.UtcNow, null));
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/auth/oauth/login", null, new OAuthLoginRequest("google", token)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await SignInAsync(elsewhere, email);
        (await StatusAsync(client, email)).Should().Be(HttpStatusCode.TooManyRequests, "the other address's sign-in clears only its own count");
    }

    [Fact]
    public async Task ASuccessfulSignIn_ClearsThatAddressesCount()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "203.0.113.7");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);

        await WrongAsync(client, email, 4);
        await SignInAsync(client, email);
        await WrongAsync(client, email, 5);

        (await StatusAsync(client, email)).Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task TriesSentAtTheSameMoment_CantGetInUnderTheLimit()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "203.0.113.7");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);

        HttpStatusCode[] answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => StatusAsync(client, email)));

        answers.Count(a => a == HttpStatusCode.UnprocessableEntity).Should().Be(5);
        answers.Count(a => a == HttpStatusCode.TooManyRequests).Should().Be(7);
    }

    [Fact]
    public async Task DeletingAnAccount_KeepsItsOwnLockout_ApartFromSignIn()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "203.0.113.7");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);
        SynthCrate.Contracts.Responses.AuthResponse open = await SignInAsync(client, email);

        async Task<HttpStatusCode> DeleteAsync(string password)
        {
            using HttpResponseMessage response = await ApiTestHost.SendAsync(
                client, HttpMethod.Post, "/api/v1/account/delete", open.AccessToken, new DeleteMyAccountRequest(password));
            return response.StatusCode;
        }

        // Five wrong passwords there lock the account actions, not sign-in.
        for (int i = 0; i < 5; i++) (await DeleteAsync(Wrong)).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await DeleteAsync(AccountApiHost.Password)).Should().Be(HttpStatusCode.TooManyRequests);
        await SignInAsync(client, email);
    }

    [Fact]
    public async Task NoKeyHoldsTheEmailOrTheAddress()
    {
        using IHost host = await StartAsync();
        using HttpClient client = From(host, "192.0.2.77");
        string email = $"Lena.{Guid.NewGuid():N}@test.local";
        await WrongAsync(client, email, 1);
        // The same account, however the address is typed.
        await WrongAsync(client, $" {email.ToUpperInvariant()} ".Trim(), 4);
        (await StatusAsync(client, email.ToLowerInvariant())).Should().Be(HttpStatusCode.TooManyRequests);

        IServer server = redis.Redis.GetServer(redis.Redis.GetEndPoints()[0]);
        List<string> keys = server.Keys(pattern: "*sign-in*").Select(k => k.ToString()).ToList();
        keys.Should().NotBeEmpty();
        keys.Should().NotContain(k => k.Contains("lena", StringComparison.OrdinalIgnoreCase) || k.Contains("test.local", StringComparison.OrdinalIgnoreCase));
        keys.Should().NotContain(k => k.Contains("192.0.2"));
        foreach (string key in keys) (await redis.Redis.GetDatabase().KeyTimeToLiveAsync(key)).Should().NotBeNull($"{key} must end by itself");
    }

    [Fact]
    public async Task WithRedisDown_SignInWorks_AndLogsAWarningWithoutTheEmail()
    {
        using LogCapture logs = new();
        await using ConnectionMultiplexer down = await ConnectionMultiplexer.ConnectAsync(
            "127.0.0.1:1,abortConnect=false,connectTimeout=200,syncTimeout=200,asyncTimeout=200,connectRetry=1");
        using IHost host = await StartAsync(services =>
        {
            logs.AddTo(services);
            services.AddSingleton<IReauthProofStore>(new RedisReauthProofStore(down));
        });
        using HttpClient client = From(host, "203.0.113.7");
        string email = AccountApiHost.NewEmail();
        await AccountApiHost.CreatePasswordAccountAsync(host, email);

        await SignInAsync(client, email);

        logs.Lines.Should().Contain(l => l.Contains("Sign-in attempts can't be counted"));
        logs.Lines.Should().NotContain(l => l.Contains(email) || l.Contains("203.0.113"));
    }
}
