using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Artists.Queries;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

/// <summary>
/// Direct creator sign-up (P2, Phi 2026-11-25) on real MySQL and real ASP.NET Core Identity: one call makes an account
/// in the "creator" role and its creator profile with a globally unique slug, and that account's GET artists/me
/// resolves the profile with no studio anywhere.
/// </summary>
[Collection("Database")]
public class RegisterCreatorIntegrationTests(DatabaseFixture fixture)
{
    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "test-secret-key-must-be-at-least-32-chars!",
            ["Jwt:Issuer"] = "test-issuer",
            ["Jwt:Audience"] = "test-audience",
            ["Jwt:AccessTokenExpiryMinutes"] = "15",
        })
        .Build();

    private async Task<(IdentityService Identity, UserManager<IdentityUser> Users)> BuildIdentityAsync()
    {
        ServiceCollection services = new();
        services.AddDbContext<AppDbContext>(opts => opts.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddDataProtection();
        services.AddIdentityCore<IdentityUser>(options => options.Password.RequireNonAlphanumeric = false)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        ServiceProvider sp = services.BuildServiceProvider();

        RoleManager<IdentityRole> roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (string role in new[] { "listener", "creator", "label_manager", "admin" })
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        UserManager<IdentityUser> users = sp.GetRequiredService<UserManager<IdentityUser>>();
        return (new IdentityService(users, fixture.CreateDbContext(), Substitute.For<IUserSessionService>(), Config, TimeProvider.System), users);
    }

    private static RegisterCreatorHandler Handler(IIdentityService identity, AppDbContext db)
    {
        IAppSettings settings = Substitute.For<IAppSettings>();
        settings.BaseUrl.Returns("https://synthcrate.test");
        return new RegisterCreatorHandler(identity, db, Substitute.For<IEmailRenderer>(), Substitute.For<INotificationService>(),
            settings, NullLogger<RegisterCreatorHandler>.Instance);
    }

    [Fact]
    public async Task RegisterCreator_CreatesACreatorAccountWithAProfile_ThatArtistsMeResolves()
    {
        (IdentityService identity, UserManager<IdentityUser> users) = await BuildIdentityAsync();
        string email = $"creator-{Guid.NewGuid():N}@test.local";
        string last = "Zeta" + Guid.NewGuid().ToString("N")[..6];

        await using (AppDbContext db = fixture.CreateDbContext())
            await Handler(identity, db).Handle(
                new RegisterCreatorCommand(new RegisterCreatorRequest(email, "Password1!", "Mira", last)), default);

        IdentityUser user = (await users.FindByEmailAsync(email))!;
        (await users.IsInRoleAsync(user, "creator")).Should().BeTrue();
        Guid userId = Guid.Parse(user.Id);

        await using AppDbContext read = fixture.CreateDbContext();
        ArtistResponse me = await new GetMyArtistHandler(read, new FakeUser(userId, "creator"))
            .Handle(new GetMyArtistQuery(), default);
        me.UserId.Should().Be(userId);
        me.Slug.Should().Be($"mira-{last.ToLowerInvariant()}");
    }

    [Fact]
    public async Task RegisterCreator_TwoCreatorsWithTheSameName_GetDistinctSlugs()
    {
        (IdentityService identity, _) = await BuildIdentityAsync();
        string last = "Same" + Guid.NewGuid().ToString("N")[..6];

        foreach (int i in new[] { 1, 2 })
        {
            await using AppDbContext db = fixture.CreateDbContext();
            await Handler(identity, db).Handle(new RegisterCreatorCommand(
                new RegisterCreatorRequest($"same-{i}-{Guid.NewGuid():N}@test.local", "Password1!", "Ana", last)), default);
        }

        await using AppDbContext read = fixture.CreateDbContext();
        List<string?> slugs = await read.Artists.Where(a => a.LastName == last).Select(a => a.Slug).ToListAsync();
        slugs.Should().HaveCount(2).And.OnlyHaveUniqueItems();
    }

    private sealed record FakeUser(Guid UserId, string Role) : ICurrentUser
    {
        public Guid? SessionId => null;
        public string? Email => null;
        public bool IsAuthenticated => true;
    }
}
