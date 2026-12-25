using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Catalog;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

/// <summary>
/// Risk-areas P1.7 on a real database and Identity store: deleting an account keeps the work. The handler runs on
/// the same scoped context Identity uses, as in the API.
/// </summary>
[Collection("Database")]
public class AccountDeletionIntegrationTests(DatabaseFixture fixture)
{
    private const string Password = "Password1!";

    private static readonly IConfiguration JwtConfig = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Generated per run (risk-areas section 4: no keys in tests or fixtures).
            ["Jwt:SecretKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)),
            ["Jwt:Issuer"] = "iss",
            ["Jwt:Audience"] = "aud",
            ["Jwt:AccessTokenExpiryMinutes"] = "15",
        })
        .Build();

    private ServiceProvider BuildServices()
    {
        ServiceCollection services = new();
        services.AddDbContext<AppDbContext>(o => o.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddDataProtection();
        services.AddIdentityCore<IdentityUser>(o => o.Password.RequireNonAlphanumeric = false)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> CreateUserAsync(AsyncServiceScope scope, string role)
    {
        RoleManager<IdentityRole> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
        IdentityService identity = new(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), scope.ServiceProvider.GetRequiredService<AppDbContext>(), Substitute.For<IUserSessionService>(), JwtConfig, TimeProvider.System);
        (bool ok, Guid userId, string[] errors) = await identity.CreateUserAsync($"{Guid.NewGuid():N}@test.local", Password, role);
        ok.Should().BeTrue(string.Join("; ", errors));
        return userId;
    }

    private static async Task DeleteAsync(AsyncServiceScope scope, Guid userId, string role)
    {
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IdentityService identity = new(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), scope.ServiceProvider.GetRequiredService<AppDbContext>(), Substitute.For<IUserSessionService>(), JwtConfig, TimeProvider.System);
        ICurrentUser caller = Substitute.For<ICurrentUser>();
        caller.UserId.Returns(userId);
        caller.Role.Returns(role);
        // These accounts have a password. Its check runs inside the verifier since D53 (A4); this test is about what
        // the deletion removes and keeps, so a substitute lets the confirmation through.
        await new DeleteMyAccountHandler(db, caller, identity, Substitute.For<SynthCrate.Application.Account.IAccountProofVerifier>(), Substitute.For<IUserSessionService>(), TimeProvider.System)
            .Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest(Password)), default);
    }

    [Fact]
    public async Task CreatorDeletesTheirAccount_CannotSignIn_LosesPrivateRows_AndTheWorkStaysPublic()
    {
        await using ServiceProvider sp = BuildServices();
        Guid userId;
        string email;
        await using (AsyncServiceScope setup = sp.CreateAsyncScope())
        {
            userId = await CreateUserAsync(setup, "creator");
            email = (await setup.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().FindByIdAsync(userId.ToString()))!.Email!;
        }
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);

        await using (AsyncServiceScope scope = sp.CreateAsyncScope())
            await DeleteAsync(scope, userId, "creator");

        await using (AsyncServiceScope after = sp.CreateAsyncScope())
        {
            IdentityService identity = new(after.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), after.ServiceProvider.GetRequiredService<AppDbContext>(), Substitute.For<IUserSessionService>(), JwtConfig, TimeProvider.System);
            (bool canSignIn, _, _) = await identity.LoginAsync(email, Password);
            canSignIn.Should().BeFalse();
        }

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Users.AnyAsync(u => u.Id == userId.ToString())).Should().BeFalse();
        Artist detached = await check.Artists.SingleAsync(a => a.Id == artist.Id);
        detached.UserId.Should().BeNull();
        detached.AccountDeletedAt.Should().NotBeNull();
        Track publicTrack = await check.Tracks.WherePubliclyVisible().SingleAsync(t => t.Id == track.Id);
        publicTrack.ArtistId.Should().Be(artist.Id);
        (await check.Releases.WherePubliclyVisible().AnyAsync(r => r.Id == release.Id && r.ArtistId == artist.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task ListenerDeletion_LeavesNoRowWithTheirUserId_ExceptTheKeptRecords()
    {
        await using ServiceProvider sp = BuildServices();
        Guid userId;
        await using (AsyncServiceScope setup = sp.CreateAsyncScope())
            userId = await CreateUserAsync(setup, "listener");
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            // D68: signed in on two devices, and signed out on a third a while ago.
            for (int i = 0; i < 3; i++)
                db.UserSessions.Add(UserSession.Start(Guid.NewGuid(), userId, new string('a', 64), "Firefox on Windows", DateTime.UtcNow, TimeSpan.FromDays(30)));
            await db.SaveChangesAsync();
        }
        Artist reviewed = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.ContentReports.Add(ContentReport.File(Domain.Moderation.ModerationTargetType.CreatorProfile, reviewed.Id,
                Domain.Moderation.ReportReason.Impersonation, userId, "Lis Tener", "lis@test.local", true, "Reason text", null, null,
                string.Empty, string.Empty, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        await using (AsyncServiceScope scope = sp.CreateAsyncScope())
            await DeleteAsync(scope, userId, "listener");

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.UserSessions.AnyAsync(s => s.UserId == userId)).Should().BeFalse();
        (await check.UserOnboardingStates.AnyAsync(o => o.UserId == userId)).Should().BeFalse();
        (await check.HelpSearchLogs.IgnoreQueryFilters().AnyAsync(h => h.UserId == userId)).Should().BeFalse();
        (await check.NotificationLogs.IgnoreQueryFilters().AnyAsync(n => n.RecipientId == userId)).Should().BeFalse();
        (await check.TrafficEvents.AnyAsync(t => t.UserId == userId)).Should().BeFalse();
        (await check.Artists.IgnoreQueryFilters().AnyAsync(a => a.UserId == userId)).Should().BeFalse();
        (await check.Users.AnyAsync(u => u.Id == userId.ToString())).Should().BeFalse();

        // Kept records: ids stay, the person's name goes. (Saved images and reviews went with UX5, 2026-11-28.)
        ContentReport report = await check.ContentReports.SingleAsync(r => r.ReporterUserId == userId);
        report.ReporterName.Should().BeNull();
        report.ReporterEmail.Should().BeNull();
    }
}
