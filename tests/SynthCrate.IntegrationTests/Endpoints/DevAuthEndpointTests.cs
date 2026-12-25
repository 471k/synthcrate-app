using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Auth;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Seed;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Local dev sign-in (2026-11-29): POST /api/v1/dev/sign-in through the real pipeline (anonymous, validated), and the
/// seeded demo accounts it signs in as, including the demo creator's profile.
/// </summary>
[Collection("Database")]
public class DevAuthEndpointTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task SignIn_Anonymous_ReturnsTheDemoAccountsTokens()
    {
        IIdentityService identity = Substitute.For<IIdentityService>();
        IUserSessionService sessions = Substitute.For<IUserSessionService>();
        Guid userId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        identity.GetUserIdByEmailAsync(DevAccounts.CreatorEmail, Arg.Any<CancellationToken>()).Returns(userId);
        identity.CanSignInAsync(userId, Arg.Any<CancellationToken>()).Returns(true);
        sessions.StartAsync(userId, Arg.Any<CancellationToken>()).Returns(new StartedSession(sessionId, "refresh"));
        identity.CreateAccessTokenAsync(userId, sessionId, Arg.Any<CancellationToken>()).Returns("access");
        using IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapDevAuthEndpoints(),
            services => services.AddSingleton(identity).AddSingleton(sessions));
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, "/api/v1/dev/sign-in", token: null, new { role = "creator" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        AuthResponse? body = await response.Content.ReadFromJsonAsync<AuthResponse>();
        body!.AccessToken.Should().Be("access");
        body.RefreshToken.Should().Be("refresh");
    }

    [Fact]
    public async Task SignIn_UnknownRole_Is422AndSignsNobodyIn()
    {
        IIdentityService identity = Substitute.For<IIdentityService>();
        IUserSessionService sessions = Substitute.For<IUserSessionService>();
        using IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapDevAuthEndpoints(),
            services => services.AddSingleton(identity).AddSingleton(sessions));
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, "/api/v1/dev/sign-in", token: null, new { role = "label_manager" });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
    }

    [Fact]
    public async Task Seeder_CreatesEveryDemoAccountAndOneCreatorProfile_AndIsIdempotent()
    {
        await using ServiceProvider sp = await BuildSeederProviderAsync();

        await DataSeeder.SeedAsync(sp);
        // An account seeded before D68 has an unconfirmed email; the next start confirms it.
        using (IServiceScope older = sp.CreateScope())
        {
            UserManager<IdentityUser> seeded = older.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            foreach (string email in DevAccounts.EmailByRole.Values)
            {
                IdentityUser account = (await seeded.FindByEmailAsync(email))!;
                account.EmailConfirmed = false;
                await seeded.UpdateAsync(account);
            }
        }
        await DataSeeder.SeedAsync(sp);

        using IServiceScope scope = sp.CreateScope();
        UserManager<IdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        foreach ((string role, string email) in DevAccounts.EmailByRole)
        {
            IdentityUser? user = await users.FindByEmailAsync(email);
            user.Should().NotBeNull(email);
            (await users.GetRolesAsync(user!)).Should().Equal(role);
            user!.EmailConfirmed.Should().BeTrue("the demo creator uploads and publishes (D68)");
        }

        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Guid creatorId = Guid.Parse(DevAccounts.CreatorUserId);
        List<Artist> profiles = await db.Artists.Where(a => a.UserId == creatorId).ToListAsync();
        profiles.Should().ContainSingle();
        profiles[0].Slug.Should().Be("cato-demo");
    }

    private async Task<ServiceProvider> BuildSeederProviderAsync()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(opts => opts.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<Microsoft.AspNetCore.Http.IHttpContextAccessor, Microsoft.AspNetCore.Http.HttpContextAccessor>();
        services.AddDataProtection();
        services.AddIdentityCore<IdentityUser>(options => options.Password.RequireNonAlphanumeric = false)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        ServiceProvider sp = services.BuildServiceProvider();
        RoleManager<IdentityRole> roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (string role in new[] { "listener", "creator", "label_manager", "admin" })
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }
        return sp;
    }
}
