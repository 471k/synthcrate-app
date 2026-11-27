using System.Text;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SynthCrate.Infrastructure.Persistence;

/// <summary>
/// Table names are snake_case everywhere (Phi, 2026-11-27). ASP.NET Identity and data-protection tables get an explicit
/// map; every other table is converted from its configured name. Hangfire's <c>hangfire_*</c> tables are created by
/// the library's own script (HangfireSchema migration) and are not in the model; <c>__EFMigrationsHistory</c> is EF's.
/// Column names are out of scope (not decided). No naming-convention package: a plain loop.
/// </summary>
internal static class TableNaming
{
    /// <summary>
    /// Inserts <c>_</c> at each lowercase-or-digit to uppercase boundary and lowercases the result. Idempotent on a name
    /// that is already snake_case.
    /// </summary>
    public static string ToSnakeCase(string name)
    {
        StringBuilder result = new(name.Length + 8);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
                result.Append('_');
            result.Append(char.ToLowerInvariant(c));
        }

        return result.ToString();
    }

    /// <summary>Identity and data-protection tables: readable names instead of the naive <c>asp_net_*</c>.</summary>
    public static void MapFrameworkTables(ModelBuilder builder)
    {
        builder.Entity<IdentityUser>().ToTable("users");
        builder.Entity<IdentityRole>().ToTable("roles");
        builder.Entity<IdentityUserRole<string>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<string>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<string>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<string>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("role_claims");
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");
    }

    /// <summary>
    /// Converts every mapped table name to snake_case. Owned types share their owner's table, view-mapped entities
    /// have no table to rename, and derived types are skipped so a shared (TPH) table is never split.
    /// </summary>
    public static void ApplySnakeCase(ModelBuilder builder)
    {
        foreach (IMutableEntityType entity in builder.Model.GetEntityTypes())
        {
            if (entity.IsOwned() || entity.GetViewName() is not null || entity.BaseType is not null)
                continue;

            string? tableName = entity.GetTableName();
            if (tableName is not null)
                entity.SetTableName(ToSnakeCase(tableName));
        }
    }
}
