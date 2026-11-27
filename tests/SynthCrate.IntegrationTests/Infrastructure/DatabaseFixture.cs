using Microsoft.EntityFrameworkCore;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

public sealed class DatabaseFixture : IAsyncLifetime
{
    // Short on purpose: EF Core's migration lock is named "__{database}_EFMigrationsLock", and MySQL caps lock names at
    // 64 characters.
    private readonly string _databaseName = $"sctest_{Guid.NewGuid():N}";

    public string ConnectionString =>
        $"Server=127.0.0.1;Port=3306;Database={_databaseName};User=root;Password=root;AllowPublicKeyRetrieval=true;SslMode=None;";

    public async Task InitializeAsync()
    {
        await using AppDbContext ctx = CreateDbContext();
        // Applies the real migrations (InitialBaseline + HangfireSchema), so every integration run proves the baseline
        // applies to MySQL (extraction P3.4). The template used EnsureCreated, which never ran a migration.
        await ctx.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using AppDbContext ctx = CreateDbContext();
        await ctx.Database.EnsureDeletedAsync();
    }

    /// <summary>A context on the test database. The template took a tenant id here; SynthCrate has one global
    /// catalog with no tenant filter (P2), so every context sees the same rows.</summary>
    public AppDbContext CreateDbContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(ConnectionString, DatabaseServerVersion.MySql)
            .Options;

        return new AppDbContext(options);
    }
}
