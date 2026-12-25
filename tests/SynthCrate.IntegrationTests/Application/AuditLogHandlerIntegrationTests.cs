using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

[Collection("Database")]
public class AuditLogHandlerIntegrationTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task GetAuditLog_AdminRead_SeesEveryEntry()
    {
        Guid targetA = Guid.NewGuid();
        Guid targetB = Guid.NewGuid();
        await Seed("Studio.Suspended", "Studio", targetA);
        await Seed("Studio.Suspended", "Studio", targetB);

        await using AppDbContext db = fixture.CreateDbContext();
        GetAuditLogHandler handler = new(db, BuildIdentity().Identity);
        AuditLogPageResponse result = await handler.Handle(new GetAuditLogQuery(), default);

        result.Items.Should().HaveCountGreaterThanOrEqualTo(2);
        result.Items.Select(i => i.TargetId).Should().Contain([targetA, targetB]);
    }

    [Fact]
    public async Task GetAuditLog_TargetFilter_CoversTheWholeEndDay()
    {
        // D01 on real MySQL: both day bounds must translate. The template also named the entry's studio; that column
        // went with tenancy (P2), so the filter is on the target instead.
        Guid studioId = Guid.NewGuid();
        await SeedAt(studioId, new DateTime(2026, 11, 13, 23, 59, 59, DateTimeKind.Utc));
        await SeedAt(studioId, new DateTime(2026, 11, 14, 0, 0, 0, DateTimeKind.Utc));
        await SeedAt(studioId, new DateTime(2026, 11, 14, 23, 59, 59, DateTimeKind.Utc));
        await SeedAt(studioId, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc));

        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogPageResponse result = await new GetAuditLogHandler(db, BuildIdentity().Identity).Handle(
            new GetAuditLogQuery(From: new DateTime(2026, 11, 14), To: new DateTime(2026, 11, 14), TargetId: studioId),
            default);

        result.TotalCount.Should().Be(2);
        result.Items.Should().OnlyContain(i => i.TargetId == studioId);
        result.Items.Select(i => i.CreatedAt.Day).Should().OnlyContain(d => d == 14);
    }

    [Fact]
    public async Task GetAuditLog_NamesStaffFromTheirAccount_FlagsADeletedOne_AndNeverNamesAClient()
    {
        // Phi, 19 Nov: the actor's current name, read from Identity when the page is read, on real MySQL.
        (IdentityService identity, UserManager<IdentityUser> users) = BuildIdentity();
        Guid owner = await CreateAccount(users, "Maria");
        Guid client = await CreateAccount(users, "Clienta");
        Guid deleted = Guid.NewGuid();
        Guid studioId = Guid.NewGuid();
        await SeedActor(studioId, owner, "label_manager");
        await SeedActor(studioId, client, "listener");
        await SeedActor(studioId, deleted, "creator");

        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogPageResponse result = await new GetAuditLogHandler(db, identity).Handle(
            new GetAuditLogQuery(TargetId: studioId), default);

        result.Items.Single(i => i.ActorUserId == owner).ActorName.Should().Be("Maria");
        result.Items.Single(i => i.ActorUserId == client).ActorName.Should().BeNull();
        result.Items.Single(i => i.ActorUserId == deleted).ActorAccountDeleted.Should().BeTrue();

        // Current, not stored: a later change to the account's given name shows on the next read.
        IdentityUser ownerUser = (await users.FindByIdAsync(owner.ToString()))!;
        Claim oldName = (await users.GetClaimsAsync(ownerUser)).Single(c => c.Type == JwtRegisteredClaimNames.GivenName);
        await users.ReplaceClaimAsync(ownerUser, oldName, new Claim(JwtRegisteredClaimNames.GivenName, "Maria Renamed"));
        AuditLogPageResponse again = await new GetAuditLogHandler(db, identity).Handle(new GetAuditLogQuery(TargetId: studioId), default);
        again.Items.Single(i => i.ActorUserId == owner).ActorName.Should().Be("Maria Renamed");
    }

    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "test-secret-key-must-be-at-least-32-chars!",
            ["Jwt:Admin"] = "test-admin",
            ["Jwt:Audience"] = "test-audience",
            ["Jwt:AccessTokenExpiryMinutes"] = "15",
        })
        .Build();

    private (IdentityService Identity, UserManager<IdentityUser> Users) BuildIdentity()
    {
        ServiceCollection services = new();
        services.AddDbContext<AppDbContext>(opts => opts.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddScoped<Microsoft.AspNetCore.Http.IHttpContextAccessor, Microsoft.AspNetCore.Http.HttpContextAccessor>();
        services.AddIdentityCore<IdentityUser>().AddEntityFrameworkStores<AppDbContext>();
        UserManager<IdentityUser> users = services.BuildServiceProvider().GetRequiredService<UserManager<IdentityUser>>();
        return (new IdentityService(users, fixture.CreateDbContext(), Substitute.For<IUserSessionService>(), Config, TimeProvider.System), users);
    }

    private static async Task<Guid> CreateAccount(UserManager<IdentityUser> users, string givenName)
    {
        IdentityUser user = new() { UserName = $"{Guid.NewGuid():N}@test.com", Email = $"{Guid.NewGuid():N}@test.com" };
        (await users.CreateAsync(user)).Succeeded.Should().BeTrue();
        await users.AddClaimAsync(user, new Claim(JwtRegisteredClaimNames.GivenName, givenName));
        return Guid.Parse(user.Id);
    }

    private async Task SeedActor(Guid studioId, Guid actorUserId, string role)
    {
        await using AppDbContext ctx = fixture.CreateDbContext();
        ctx.AuditLogEntries.Add(AuditLogEntry.Create(actorUserId, role, "Studio.Suspended", "Studio", studioId, "{}"));
        await ctx.SaveChangesAsync();
    }

    private async Task SeedAt(Guid studioId, DateTime createdAtUtc)
    {
        await using AppDbContext ctx = fixture.CreateDbContext();
        AuditLogEntry entry = AuditLogEntry.Create(
            Guid.NewGuid(), "admin", "Studio.Suspended", "Studio", studioId, "{}");
        ctx.AuditLogEntries.Add(entry);
        ctx.Entry(entry).Property(e => e.CreatedAt).CurrentValue = createdAtUtc;
        await ctx.SaveChangesAsync();
    }

    private async Task Seed(string action, string targetType, Guid targetId)
    {
        await using AppDbContext ctx = fixture.CreateDbContext();
        ctx.AuditLogEntries.Add(AuditLogEntry.Create(
            Guid.NewGuid(), "label_manager", action, targetType, targetId, "{}"));
        await ctx.SaveChangesAsync();
    }
}
