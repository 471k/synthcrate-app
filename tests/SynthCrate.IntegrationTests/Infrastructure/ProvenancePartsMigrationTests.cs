using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D31 PV6: the AddProvenanceParts migration backfills v1 rows. A database is migrated to the migration before it,
/// every v1 combination (vocals mode × editing flags) is inserted into <c>track_provenances</c> and
/// <c>track_provenance_history</c>, then the database is migrated to the latest version. Each row must get the parts of
/// PV6, keep its v1 fields, and (current rows only) the AS1 label of PV4. The empty-database case is every other
/// integration test: <see cref="DatabaseFixture"/> applies all migrations to a new database.
/// </summary>
public sealed class ProvenancePartsMigrationTests : IAsyncLifetime
{
    private const string MigrationBefore = "20261201131232_AddTrackStoragePurgedAt";

    private readonly string _databaseName = $"sctest_{Guid.NewGuid():N}";

    private static readonly HumanEditing[] EditingCombinations =
        [HumanEditing.None, HumanEditing.Edited, HumanEditing.Arranged, HumanEditing.Edited | HumanEditing.Arranged];

    private string ConnectionString =>
        $"Server=127.0.0.1;Port=3306;Database={_databaseName};User=root;Password=root;AllowPublicKeyRetrieval=true;SslMode=None;";

    private AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseMySql(ConnectionString, DatabaseServerVersion.MySql).Options);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using AppDbContext ctx = CreateDbContext();
        await ctx.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task V1Rows_GetTheirParts_KeepTheirV1Fields_AndCurrentRowsGetTheLabel()
    {
        Dictionary<Guid, (VocalsMode Vocals, HumanEditing Editing)> rows = [];
        await using (AppDbContext ctx = CreateDbContext())
        {
            await ctx.GetService<IMigrator>().MigrateAsync(MigrationBefore);
            ctx.Database.GetPendingMigrations().Should().Contain(m => m.EndsWith("_AddProvenanceParts"));

            await ctx.Database.OpenConnectionAsync();
            // The rows stand alone: no track, user or release rows are needed to prove the column mapping.
            await ctx.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 0;");
            DateTime at = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            foreach (VocalsMode vocals in Enum.GetValues<VocalsMode>())
                foreach (HumanEditing editing in EditingCombinations)
                {
                    Guid trackId = Guid.NewGuid();
                    rows[trackId] = (vocals, editing);
                    await ctx.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO track_provenances (TrackId, GeneratorId, GeneratorVersion, OtherGeneratorName, VocalsMode,
                        HumanEditing, DisclosureText, AttestationVersion, AttestedAt, AttestedByUserId, AiClassification,
                        CreatedAt, UpdatedAt)
                    VALUES ({trackId}, {AiGeneratorSeed.Suno}, 'v5', NULL, {vocals.ToString()}, {(int)editing}, NULL, 0,
                        {at}, {Guid.NewGuid()}, NULL, {at}, {at});
                    """);
                    await ctx.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO track_provenance_history (Id, TrackId, GeneratorId, GeneratorVersion, OtherGeneratorName,
                        VocalsMode, HumanEditing, DisclosureText, AttestationVersion, AttestedAt, AttestedByUserId, RecordedAt)
                    VALUES ({Guid.NewGuid()}, {trackId}, {AiGeneratorSeed.Suno}, 'v5', NULL, {vocals.ToString()},
                        {(int)editing}, NULL, 0, {at}, {Guid.NewGuid()}, {at});
                    """);
                }
            await ctx.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 1;");
            await ctx.Database.CloseConnectionAsync();
        }

        await using (AppDbContext ctx = CreateDbContext())
        {
            await ctx.Database.MigrateAsync();
            ctx.Database.GetPendingMigrations().Should().BeEmpty();
        }

        await using AppDbContext db = CreateDbContext();
        List<Guid> ids = rows.Keys.ToList();
        List<TrackProvenance> current = await db.TrackProvenances.AsNoTracking().Where(p => ids.Contains(p.TrackId)).ToListAsync();
        List<TrackProvenanceHistory> history = await db.TrackProvenanceHistory.AsNoTracking().Where(h => ids.Contains(h.TrackId)).ToListAsync();
        current.Should().HaveCount(16);
        history.Should().HaveCount(16);

        foreach (TrackProvenance p in current)
        {
            (VocalsMode vocals, HumanEditing editing) = rows[p.TrackId];
            string because = $"{vocals} + {editing}";
            p.Parts.Should().Be(Expected(vocals, editing), because);
            p.VocalsMode.Should().Be(vocals, because);
            p.HumanEditing.Should().Be(editing, because);
            p.GeneratorPlan.Should().BeNull(because);
            p.DownloadChannel.Should().BeNull(because);
            p.AiClassification.Should().Be(
                vocals is VocalsMode.Instrumental or VocalsMode.SyntheticVocals && !editing.HasFlag(HumanEditing.Arranged)
                    ? AiClassification.FullyAi
                    : AiClassification.AiAssisted,
                because);
        }

        foreach (TrackProvenanceHistory h in history)
        {
            (VocalsMode vocals, HumanEditing editing) = rows[h.TrackId];
            ProvenanceParts expected = Expected(vocals, editing);
            new ProvenanceParts(new(h.CompositionOrigin, h.CompositionToolName), new(h.LyricsOrigin, h.LyricsToolName),
                    new(h.VocalsOrigin, h.VocalsToolName), new(h.InstrumentationOrigin, h.InstrumentationToolName),
                    new(h.PostProductionOrigin, h.PostProductionToolName))
                .Should().Be(expected, $"history {vocals} + {editing}");
            h.GeneratorPlan.Should().BeNull();
            h.DownloadChannel.Should().BeNull();
        }
    }

    /// <summary>PV6, written out again here rather than calling the code under test.</summary>
    private static ProvenanceParts Expected(VocalsMode vocals, HumanEditing editing) => new(
        new(editing.HasFlag(HumanEditing.Arranged) ? PartOrigin.AiAssisted : PartOrigin.AiGenerated),
        new(vocals == VocalsMode.Instrumental ? PartOrigin.NotApplicable : PartOrigin.AiGenerated),
        new(vocals switch
        {
            VocalsMode.Instrumental => PartOrigin.NotApplicable,
            VocalsMode.SyntheticVocals => PartOrigin.AiGenerated,
            VocalsMode.HumanVocals => PartOrigin.Human,
            _ => PartOrigin.AiAssisted,
        }),
        new(PartOrigin.AiGenerated),
        new(editing.HasFlag(HumanEditing.Edited) ? PartOrigin.Human : PartOrigin.AiGenerated));
}
