using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

[Collection("Database")]
public class IdentityServiceTests(DatabaseFixture fixture)
{
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();

    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "test-secret-key-must-be-at-least-32-chars!",
            ["Jwt:Issuer"] = "test-issuer",
            ["Jwt:Audience"] = "test-audience",
            ["Jwt:AccessTokenExpiryMinutes"] = "15"
        })
        .Build();

    private IdentityService CreateSut(UserManager<IdentityUser> userManager) =>
        new(userManager, fixture.CreateDbContext(), _sessions, Config, TimeProvider.System);

    /// <summary>A verified sign-in, then the access token its session gets.</summary>
    private static async Task<string?> SignInAsync(IdentityService sut, string email)
    {
        (bool success, Guid userId, string? _) = await sut.LoginAsync(email, "Password1!");
        success.Should().BeTrue();
        return await sut.CreateAccessTokenAsync(userId, Guid.NewGuid(), default);
    }

    private async Task<UserManager<IdentityUser>> BuildUserManagerAsync()
    {
        ServiceCollection services = new();

        services.AddDbContext<AppDbContext>(opts =>
            opts.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddScoped<Microsoft.AspNetCore.Http.IHttpContextAccessor,
                           Microsoft.AspNetCore.Http.HttpContextAccessor>();
        services.AddDataProtection();

        services.AddIdentityCore<IdentityUser>(options =>
            options.Password.RequireNonAlphanumeric = false)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        ServiceProvider sp = services.BuildServiceProvider();

        RoleManager<IdentityRole> roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (string role in new[] { "listener", "creator", "label_manager", "admin" })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        return sp.GetRequiredService<UserManager<IdentityUser>>();
    }

    [Fact]
    public async Task CreateUserAsync_ValidCredentials_ReturnsSuccess()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);

        (bool success, Guid _, string[] errors) = await sut.CreateUserAsync(
            UniqueEmail(), "Password1!", "label_manager");

        success.Should().BeTrue();
        errors.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateUserAsync_DuplicateEmail_ReturnsFalseWithErrors()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();

        await sut.CreateUserAsync(email, "Password1!", "label_manager");
        (bool success, Guid _, string[] errors) = await sut.CreateUserAsync(email, "Password1!", "label_manager");

        success.Should().BeFalse();
        errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task CreateUserAsync_WeakPassword_ReturnsFalseWithErrors()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);

        (bool success, Guid _, string[] errors) = await sut.CreateUserAsync(UniqueEmail(), "123", "label_manager");

        success.Should().BeFalse();
        errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task CreateUserAsync_ValidUser_AssignsRoleCorrectly()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();

        await sut.CreateUserAsync(email, "Password1!", "creator");

        IdentityUser? user = await um.FindByEmailAsync(email);
        IList<string> roles = await um.GetRolesAsync(user!);
        roles.Should().Contain("creator");
    }

    [Fact]
    public async Task GetUserRolesAsync_ExistingUser_ReturnsAssignedRoles()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();

        (bool _, Guid userId, string[] _) = await sut.CreateUserAsync(email, "Password1!", "label_manager");

        IReadOnlyList<string> roles = await sut.GetUserRolesAsync(userId, default);

        roles.Should().Contain("label_manager");
    }

    [Fact]
    public async Task GetUserRolesAsync_NoSuchUser_ReturnsEmpty()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);

        IReadOnlyList<string> roles = await sut.GetUserRolesAsync(Guid.NewGuid(), default);

        roles.Should().BeEmpty();
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsTheUsersId()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "listener");

        (bool success, Guid userId, string? error) = await sut.LoginAsync(email, "Password1!");

        success.Should().BeTrue();
        userId.Should().Be(Guid.Parse((await um.FindByEmailAsync(email))!.Id));
        error.Should().BeNull();
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsFalse()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "listener");

        (bool success, _, string? error) = await sut.LoginAsync(email, "WrongPassword!");

        success.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task LoginAsync_NonExistentUser_ReturnsFalse()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);

        (bool success, _, _) = await sut.LoginAsync("nobody@example.com", "Password1!");

        success.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAccessTokenAsync_TokenContainsSubClaim()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "label_manager");

        string? token = await SignInAsync(sut, email);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Should().Contain(c => c.Type == JwtRegisteredClaimNames.Sub);
    }

    [Fact]
    public async Task CreateAccessTokenAsync_TokenContainsEmailClaim()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "label_manager");

        string? token = await SignInAsync(sut, email);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Should().Contain(c =>
            c.Type == JwtRegisteredClaimNames.Email && c.Value == email);
    }

    [Fact]
    public async Task CreateAccessTokenAsync_TokenContainsRoleClaim()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "creator");

        string? token = await SignInAsync(sut, email);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "creator");
    }

    [Fact]
    public async Task CreateAccessTokenAsync_TokenCarriesNoTenantIdClaim()
    {
        // The template issued a tenant_id claim for the caller's studio; SynthCrate has one global catalog (P2.3).
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "creator");

        string? token = await SignInAsync(sut, email);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Should().NotContain(c => c.Type == "tenant_id");
    }

    [Fact]
    public async Task CreateAccessTokenAsync_TokenExpiryIsCorrect()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        await sut.CreateUserAsync(email, "Password1!", "listener");

        string? token = await SignInAsync(sut, email);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.ValidTo.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(15), TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task CreateAccessTokenAsync_CarriesTheSessionsId()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());
        Guid sessionId = Guid.NewGuid();

        string? token = await sut.CreateAccessTokenAsync(userId, sessionId, default);

        JwtSecurityToken jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Claims.Should().ContainSingle(c => c.Type == JwtRegisteredClaimNames.Sid).Which.Value.Should().Be(sessionId.ToString());
    }

    [Fact]
    public async Task CreateAccessTokenAsync_ABlockedOrMissingAccount_GetsNone()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());
        await sut.DisableLoginAsync(userId, default);

        (await sut.CreateAccessTokenAsync(userId, Guid.NewGuid(), default)).Should().BeNull();
        (await sut.CanSignInAsync(userId, default)).Should().BeFalse();
        (await sut.CreateAccessTokenAsync(Guid.NewGuid(), Guid.NewGuid(), default)).Should().BeNull();
        (await sut.CanSignInAsync(Guid.NewGuid(), default)).Should().BeFalse();
    }

    [Fact]
    public async Task DisableLoginAsync_EndsEverySession()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());

        await sut.DisableLoginAsync(userId, default);

        await _sessions.Received(1).EndAllAsync(userId, SessionEndReason.AccountBlocked, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateChangeEmailTokenAsync_CorrectPassword_ReturnsToken()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        Guid userId = (await CreateAndFetchUserAsync(sut, um, email)).Item2;

        (bool success, string? token, string[] errors, bool emailTaken) =
            await sut.GenerateChangeEmailTokenAsync(userId, "Password1!", UniqueEmail(), default);

        success.Should().BeTrue();
        token.Should().NotBeNullOrEmpty();
        errors.Should().BeEmpty();
        emailTaken.Should().BeFalse();
    }

    [Fact]
    public async Task GenerateChangeEmailTokenAsync_WrongPassword_ReturnsFalse()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string email = UniqueEmail();
        Guid userId = (await CreateAndFetchUserAsync(sut, um, email)).Item2;

        (bool success, string? token, string[] errors, bool emailTaken) =
            await sut.GenerateChangeEmailTokenAsync(userId, "WrongPassword!", UniqueEmail(), default);

        success.Should().BeFalse();
        token.Should().BeNull();
        errors.Should().NotBeEmpty();
        emailTaken.Should().BeFalse();
    }

    [Fact]
    public async Task GenerateChangeEmailTokenAsync_NewEmailAlreadyRegistered_ReturnsEmailTaken()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        string otherEmail = UniqueEmail();
        await sut.CreateUserAsync(otherEmail, "Password1!", "listener");
        Guid userId = (await CreateAndFetchUserAsync(sut, um, UniqueEmail())).Item2;

        (bool success, _, _, bool emailTaken) =
            await sut.GenerateChangeEmailTokenAsync(userId, "Password1!", otherEmail, default);

        success.Should().BeFalse();
        emailTaken.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmChangeEmailAsync_ValidToken_UpdatesEmailAndUserName()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());
        string newEmail = UniqueEmail();
        (_, string? token, _, _) = await sut.GenerateChangeEmailTokenAsync(userId, "Password1!", newEmail, default);

        (bool success, string[] errors, bool tokenInvalid, bool emailTaken) =
            await sut.ConfirmChangeEmailAsync(userId, newEmail, token!, default);

        success.Should().BeTrue();
        errors.Should().BeEmpty();
        tokenInvalid.Should().BeFalse();
        emailTaken.Should().BeFalse();

        IdentityUser updated = (await um.FindByIdAsync(userId.ToString()))!;
        updated.Email.Should().Be(newEmail);
        updated.UserName.Should().Be(newEmail);
    }

    [Fact]
    public async Task ConfirmChangeEmailAsync_ValidToken_AllowsLoginWithNewEmail()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());
        string newEmail = UniqueEmail();
        (_, string? token, _, _) = await sut.GenerateChangeEmailTokenAsync(userId, "Password1!", newEmail, default);
        await sut.ConfirmChangeEmailAsync(userId, newEmail, token!, default);

        (bool success, Guid signedIn, string? error) = await sut.LoginAsync(newEmail, "Password1!");

        success.Should().BeTrue();
        signedIn.Should().Be(userId);
        error.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmChangeEmailAsync_BogusToken_ReturnsTokenInvalid()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());

        (bool success, _, bool tokenInvalid, _) =
            await sut.ConfirmChangeEmailAsync(userId, UniqueEmail(), "not-a-real-token", default);

        success.Should().BeFalse();
        tokenInvalid.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmChangeEmailAsync_EmailClaimedByAnotherAccountSinceRequest_ReturnsEmailTaken()
    {
        UserManager<IdentityUser> um = await BuildUserManagerAsync();
        IdentityService sut = CreateSut(um);
        (string _, Guid userId) = await CreateAndFetchUserAsync(sut, um, UniqueEmail());
        string contestedEmail = UniqueEmail();
        (_, string? token, _, _) = await sut.GenerateChangeEmailTokenAsync(userId, "Password1!", contestedEmail, default);

        // Someone else registers the same address after the token was issued but before it's confirmed.
        await sut.CreateUserAsync(contestedEmail, "Password1!", "listener");

        (bool success, _, bool tokenInvalid, bool emailTaken) =
            await sut.ConfirmChangeEmailAsync(userId, contestedEmail, token!, default);

        success.Should().BeFalse();
        tokenInvalid.Should().BeFalse();
        emailTaken.Should().BeTrue();
    }

    private static async Task<(string Email, Guid UserId)> CreateAndFetchUserAsync(
        IdentityService sut, UserManager<IdentityUser> um, string email)
    {
        await sut.CreateUserAsync(email, "Password1!", "listener");
        IdentityUser user = (await um.FindByEmailAsync(email))!;
        return (email, Guid.Parse(user.Id));
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@test.com";


}
