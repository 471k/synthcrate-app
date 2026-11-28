using System.Data.Common;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// Pre-run cleanup P3: snake_case table names everywhere (Phi, 2026-11-27), except Hangfire's own <c>hangfire_*</c>
/// tables (the library's script, kept byte-identical) and EF's <c>__EFMigrationsHistory</c>.
///
/// The model checks pin the names the code asks for, whatever the server does with case. The database check reads
/// what the migrations actually created; a server with <c>lower_case_table_names=1</c> (the Windows default) stores
/// every name lowercased, so it also asserts the expected new names exist, which a lowercased old baseline
/// (<c>aspnetusers</c>, <c>portfolioimages</c>) would not satisfy. The exclusions compare case-insensitively for the
/// same reason.
/// </summary>
[Collection("Database")]
public class TableNamingIntegrationTests(DatabaseFixture fixture)
{
    private static readonly Regex SnakeCase = new("^[a-z][a-z0-9_]*$", RegexOptions.Compiled);

    [Fact]
    public void TheModel_MapsEveryTableToASnakeCaseName()
    {
        using AppDbContext db = new AppDbContextFactory().CreateDbContext([]);

        string[] offenders = db.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .OfType<string>()
            .Where(name => !SnakeCase.IsMatch(name))
            .Distinct()
            .ToArray();

        offenders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityUser", "users")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityRole", "roles")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityUserRole<string>", "user_roles")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityUserClaim<string>", "user_claims")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityUserLogin<string>", "user_logins")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityUserToken<string>", "user_tokens")]
    [InlineData("Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>", "role_claims")]
    [InlineData("Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey", "data_protection_keys")]
    public void TheModel_GivesFrameworkTablesTheirExplicitNames(string entityName, string table)
    {
        using AppDbContext db = new AppDbContextFactory().CreateDbContext([]);

        IEntityType? entity = db.Model.FindEntityType(entityName);

        entity.Should().NotBeNull();
        entity!.GetTableName().Should().Be(table);
    }

    [Fact]
    public async Task EveryTableInTheMigratedDatabase_IsSnakeCase()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        DbConnection connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE()";

        List<string> tables = [];
        await using (DbDataReader reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                tables.Add(reader.GetString(0));
        }

        tables.Should().Contain(["artists", "users", "roles", "user_roles", "data_protection_keys", "track_ai_scans",
            "audit_log_entries", "content_reports"]); // conduct_reports became content_reports (risk-areas P5)
        // UX5 (2026-11-28) dropped the template portfolio, its reviews and saved images.
        tables.Should().NotContain(["portfolio_images", "saved_portfolio_images", "reviews"]);
        tables.Where(t => !t.StartsWith("hangfire_", StringComparison.OrdinalIgnoreCase)
                       && !t.Equals("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase))
              .Where(t => !SnakeCase.IsMatch(t))
              .Should().BeEmpty();
    }
}
