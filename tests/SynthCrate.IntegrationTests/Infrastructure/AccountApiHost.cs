using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Extensions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.MailKit;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// Stands in for Google and Apple (D51): a test registers the claims a token carries and gets the token back. A token
/// nobody registered is invalid, as a bad signature or an expired token is for the real validator.
/// </summary>
public sealed class FakeOAuthTokenValidator : IOAuthTokenValidator
{
    private readonly ConcurrentDictionary<string, OAuthUserInfo> _tokens = new();

    /// <summary>A token carrying these claims. The text is random, so a log line that holds it can be found.</summary>
    public string TokenFor(OAuthUserInfo info)
    {
        string token = $"id-token-{Guid.NewGuid():N}";
        _tokens[token] = info;
        return token;
    }

    public Task<OAuthUserInfo> ValidateGoogleTokenAsync(string idToken, CancellationToken ct) => Task.FromResult(Read(idToken, "Google"));

    public Task<OAuthUserInfo> ValidateAppleTokenAsync(string idToken, CancellationToken ct) => Task.FromResult(Read(idToken, "Apple"));

    private OAuthUserInfo Read(string idToken, string provider) =>
        _tokens.TryGetValue(idToken, out OAuthUserInfo? info) ? info : throw new InvalidOperationException($"Invalid {provider} ID token.");
}

/// <summary>Keeps the emails the app sends (D51): the account-action link is read from here, as a person reads their inbox.</summary>
public sealed class CapturingNotificationService : INotificationService
{
    public sealed record SentEmail(string To, string Subject, string Body);

    private readonly ConcurrentQueue<SentEmail> _emails = new();

    public IReadOnlyList<SentEmail> Emails => _emails.ToArray();

    public Task SendEmailAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        _emails.Enqueue(new SentEmail(to, subject, body));
        return Task.CompletedTask;
    }

    public Task SendEmailAsync(string to, string subject, string body, string? replyTo, CancellationToken ct = default) =>
        SendEmailAsync(to, subject, body, ct);

    public Task SendSmsAsync(string to, string body, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>
/// Which sessions ended (D68), for a host without Redis. The Redis one is tested in <c>UserSessionEndpointTests</c>.
/// </summary>
public sealed class FakeEndedSessionMarks : IEndedSessionMarks
{
    private readonly ConcurrentDictionary<Guid, bool> _ended = new();

    public Task MarkAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct)
    {
        foreach (Guid id in sessionIds) _ended[id] = true;
        return Task.CompletedTask;
    }

    public Task<bool> IsEndedAsync(Guid sessionId, CancellationToken ct) => Task.FromResult(_ended.ContainsKey(sessionId));
}

/// <summary>
/// D51: the account and sign-in endpoints on a real Identity store (the test database), with the production password
/// options. Google and Apple are <see cref="FakeOAuthTokenValidator"/>; mail is kept by
/// <see cref="CapturingNotificationService"/>. Authentication is the API's own (D68), so an access token from sign-in works
/// here and stops with its session. It shares <see cref="ApiTestHost"/>'s signing key, so <see cref="ApiTestHost.Token"/>
/// (no session) works too.
/// </summary>
public static class AccountApiHost
{
    public const string Password = "Password1!";

    public static Task<IHost> StartAsync(
        DatabaseFixture fixture,
        Action<IEndpointRouteBuilder> mapEndpoints,
        FakeOAuthTokenValidator validator,
        Action<IServiceCollection>? more = null,
        Action<IApplicationBuilder>? pipeline = null)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = ApiTestHost.SigningKeyValue,
                ["Jwt:Issuer"] = "iss",
                ["Jwt:Audience"] = "aud",
                ["Jwt:AccessTokenExpiryMinutes"] = "15",
            })
            .Build();
        return ApiTestHost.StartAsync(fixture, mapEndpoints, services =>
        {
            services.AddDataProtection();
            // The API's own password options (InfrastructureServiceExtensions).
            services.AddIdentityCore<IdentityUser>(options =>
                {
                    options.Password.RequireDigit = true;
                    options.Password.RequiredLength = 8;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Lockout.MaxFailedAccessAttempts = 5;
                })
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();
            services.AddSingleton(configuration);
            // Registered after ApiTestHost's substitute, so this one is resolved.
            services.AddScoped<IIdentityService, IdentityService>();
            services.AddSingleton<IUserAgentParser, UserAgentParserService>();
            services.AddScoped<IClientDevice, HttpClientDevice>();
            services.AddSingleton<IEndedSessionMarks, FakeEndedSessionMarks>();
            services.AddScoped<IUserSessionService, UserSessionService>();
            services.AddScoped<SynthCrate.Application.Account.AccountNotices>();
            services.AddSingleton<IOAuthTokenValidator>(validator);
            services.AddSingleton<IEmailRenderer, EmailRenderer>();
            services.AddSingleton<IAppSettings>(new TestAppSettings());
            services.AddSingleton<CapturingNotificationService>();
            services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<CapturingNotificationService>());
            more?.Invoke(services);
        }, pipeline, services => services.AddApiAuthentication(configuration));
    }

    /// <summary>A new address nobody else in the test database has.</summary>
    public static string NewEmail() => $"{Guid.NewGuid():N}@test.local";

    public static async Task EnsureRolesAsync(IHost host)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        RoleManager<IdentityRole> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (string role in new[] { "listener", "creator", "label_manager", "admin" })
        {
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
        }
    }

    /// <summary>An account with a password, as email sign-up creates one.</summary>
    public static async Task<Guid> CreatePasswordAccountAsync(IHost host, string email, string role = "listener")
    {
        await EnsureRolesAsync(host);
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IIdentityService identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        (bool ok, Guid userId, string[] errors) = await identity.CreateUserAsync(email, Password, role);
        if (!ok) throw new InvalidOperationException(string.Join("; ", errors));
        return userId;
    }

    /// <summary>What a press on the link in the confirmation email does, without the email.</summary>
    public static async Task ConfirmEmailAsync(IHost host, Guid userId)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IIdentityService identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        (bool ok, string[] errors) = await identity.ConfirmEmailAsync(userId, await identity.GenerateEmailConfirmationTokenAsync(userId), CancellationToken.None);
        if (!ok) throw new InvalidOperationException(string.Join("; ", errors));
    }

    /// <summary>An account without a password, as Google or Apple sign-up creates one; with that provider's login when a sub is given.</summary>
    public static async Task<Guid> CreatePasswordlessAccountAsync(
        IHost host, string email, string? provider = null, string? sub = null, string role = "listener")
    {
        await EnsureRolesAsync(host);
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IIdentityService identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        (bool ok, Guid userId, string[] errors) = await identity.CreateOAuthUserAsync(email, role, null);
        if (!ok) throw new InvalidOperationException(string.Join("; ", errors));
        if (provider is not null && sub is not null && !await identity.AddLoginAsync(userId, provider, sub, default))
            throw new InvalidOperationException("The provider login was not stored.");
        return userId;
    }

    /// <summary>The account's stored provider logins, straight from the Identity table.</summary>
    public static async Task<IReadOnlyList<UserLoginInfo>> LoginsAsync(IHost host, Guid userId)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        UserManager<IdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        IdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        return (await users.GetLoginsAsync(user)).ToList();
    }

    /// <summary>Sets the account's email and user name directly, as a confirmed email change leaves them.</summary>
    public static async Task SetEmailAsync(IHost host, Guid userId, string newEmail)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        UserManager<IdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        IdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        IdentityResult email = await users.SetEmailAsync(user, newEmail);
        IdentityResult name = await users.SetUserNameAsync(user, newEmail);
        if (!email.Succeeded || !name.Succeeded) throw new InvalidOperationException("The email was not changed.");
    }
}
