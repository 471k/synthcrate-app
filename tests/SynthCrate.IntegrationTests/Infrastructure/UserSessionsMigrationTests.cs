using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D68: <c>AddUserSessions</c> deletes the old refresh tokens, which Identity's user-token table held in clear, and no
/// other row of that table. The empty-database case is every other integration test (<see cref="DatabaseFixture"/>).
/// </summary>
public sealed class UserSessionsMigrationTests : IAsyncLifetime
{
    private const string MigrationBefore = "20261217145759_AddTrackPreview";

    private readonly string _databaseName = $"sctest_{Guid.NewGuid():N}";

    private AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>().UseMySql(
        $"Server=127.0.0.1;Port=3306;Database={_databaseName};User=root;Password=root;AllowPublicKeyRetrieval=true;SslMode=None;",
        DatabaseServerVersion.MySql).Options);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using AppDbContext ctx = CreateDbContext();
        await ctx.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task TheOldRefreshTokensGo_AndOtherUserTokensStay()
    {
        string userId = Guid.NewGuid().ToString();
        await using (AppDbContext ctx = CreateDbContext())
        {
            await ctx.GetService<IMigrator>().MigrateAsync(MigrationBefore);
            ctx.Users.Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = userId, UserName = "a", Email = "a@test.local" });
            foreach ((string provider, string name) in new[]
            {
                ("App", "RefreshToken"), ("App", "RefreshTokenIssuedAt"), ("App", "Other"), ("[AspNetUserStore]", "RefreshToken"),
            })
            {
                ctx.UserTokens.Add(new Microsoft.AspNetCore.Identity.IdentityUserToken<string>
                {
                    UserId = userId,
                    LoginProvider = provider,
                    Name = name,
                    Value = "x",
                });
            }
            await ctx.SaveChangesAsync();
        }

        await using (AppDbContext ctx = CreateDbContext()) await ctx.Database.MigrateAsync();

        await using AppDbContext db = CreateDbContext();
        List<string> left = await db.UserTokens.Select(t => t.LoginProvider + "/" + t.Name).ToListAsync();
        left.Should().BeEquivalentTo(["App/Other", "[AspNetUserStore]/RefreshToken"]);
        (await db.UserSessions.AnyAsync()).Should().BeFalse();
    }
}
