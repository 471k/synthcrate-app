using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>
/// The seeded AI generator list (risk-areas P2.1). Names verified by a web search on 2026-11-27 (sources in the run
/// report); admins maintain the list afterwards. Ids are fixed so the seed is stable across migrations.
/// </summary>
public static class AiGeneratorSeed
{
    public static readonly Guid Suno = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a01");
    public static readonly Guid Udio = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a02");
    public static readonly Guid ElevenMusic = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a03");
    public static readonly Guid Mureka = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a04");
    public static readonly Guid Aiva = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a05");
    public static readonly Guid Soundraw = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a06");
    public static readonly Guid Other = new("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8aff");

    public static readonly DateTime PlaceholderEffectiveFrom = new(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc);
}

public class AiGeneratorConfiguration : IEntityTypeConfiguration<AiGenerator>
{
    public void Configure(EntityTypeBuilder<AiGenerator> builder)
    {
        builder.ToTable("ai_generators");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
        builder.Property(g => g.Slug).HasMaxLength(80).IsRequired();
        builder.Ignore(g => g.IsOther);
        builder.HasIndex(g => g.Slug).IsUnique().HasDatabaseName("ix_ai_generators_slug");
        builder.HasIndex(g => new { g.IsActive, g.SortOrder }).HasDatabaseName("ix_ai_generators_is_active_sort_order");

        builder.HasData(
            new { Id = AiGeneratorSeed.Suno, Name = "Suno", Slug = "suno", IsActive = true, SortOrder = 10 },
            new { Id = AiGeneratorSeed.Udio, Name = "Udio", Slug = "udio", IsActive = true, SortOrder = 20 },
            new { Id = AiGeneratorSeed.ElevenMusic, Name = "Eleven Music (ElevenLabs)", Slug = "eleven-music", IsActive = true, SortOrder = 30 },
            new { Id = AiGeneratorSeed.Mureka, Name = "Mureka", Slug = "mureka", IsActive = true, SortOrder = 40 },
            new { Id = AiGeneratorSeed.Aiva, Name = "AIVA", Slug = "aiva", IsActive = true, SortOrder = 50 },
            new { Id = AiGeneratorSeed.Soundraw, Name = "Soundraw", Slug = "soundraw", IsActive = true, SortOrder = 60 },
            new { Id = AiGeneratorSeed.Other, Name = "Other", Slug = AiGenerator.OtherSlug, IsActive = true, SortOrder = 1000 });
    }
}

public class AttestationWordingConfiguration : IEntityTypeConfiguration<AttestationWording>
{
    public void Configure(EntityTypeBuilder<AttestationWording> builder)
    {
        builder.ToTable("attestation_wordings");
        builder.HasKey(w => w.Version);
        builder.Property(w => w.Version).ValueGeneratedNever();
        builder.Property(w => w.Text).HasMaxLength(4000).IsRequired();

        builder.HasData(new
        {
            Version = 0,
            Text = AttestationWording.PlaceholderText,
            IsPlaceholder = true,
            EffectiveFrom = AiGeneratorSeed.PlaceholderEffectiveFrom,
        });
    }
}

public class TrackProvenanceConfiguration : IEntityTypeConfiguration<TrackProvenance>
{
    public void Configure(EntityTypeBuilder<TrackProvenance> builder)
    {
        builder.ToTable("track_provenances");
        builder.HasKey(p => p.TrackId);
        builder.Property(p => p.GeneratorVersion).HasMaxLength(64).IsRequired();
        builder.Property(p => p.OtherGeneratorName).HasMaxLength(100);
        builder.Property(p => p.VocalsMode).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.HumanEditing).IsRequired();
        builder.Property(p => p.DisclosureText).HasMaxLength(1000);
        builder.Property(p => p.AiClassification).HasConversion<string>().HasMaxLength(20);
        ProvenancePartColumns.Configure(builder);
        builder.Ignore(p => p.Parts);

        builder.HasOne<Track>()
               .WithOne(t => t.Provenance)
               .HasForeignKey<TrackProvenance>(p => p.TrackId)
               .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.Generator)
               .WithMany()
               .HasForeignKey(p => p.GeneratorId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AttestationWording>()
               .WithMany()
               .HasForeignKey(p => p.AttestationVersion)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.GeneratorId).HasDatabaseName("ix_track_provenances_generator_id");
        builder.HasIndex(p => p.AttestationVersion).HasDatabaseName("ix_track_provenances_attestation_version");
    }
}

public class TrackProvenanceHistoryConfiguration : IEntityTypeConfiguration<TrackProvenanceHistory>
{
    public void Configure(EntityTypeBuilder<TrackProvenanceHistory> builder)
    {
        builder.ToTable("track_provenance_history");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.GeneratorVersion).HasMaxLength(64).IsRequired();
        builder.Property(h => h.OtherGeneratorName).HasMaxLength(100);
        builder.Property(h => h.VocalsMode).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(h => h.DisclosureText).HasMaxLength(1000);
        ProvenancePartColumns.Configure(builder);

        builder.HasOne<Track>()
               .WithMany()
               .HasForeignKey(h => h.TrackId)
               .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(h => new { h.TrackId, h.RecordedAt }).HasDatabaseName("ix_track_provenance_history_track_id_recorded_at");
    }
}

/// <summary>
/// The provenance v2 columns (D31, PV1, PV5), shared by <c>track_provenances</c> and <c>track_provenance_history</c>:
/// five non-null origins and five nullable tool names (explicit columns, so later filters can query them), the
/// generator plan and the download channel (nullable: rows declared before D31 have neither). Enums as strings.
/// </summary>
internal static class ProvenancePartColumns
{
    public static void Configure<T>(EntityTypeBuilder<T> builder) where T : class
    {
        foreach (string part in Enum.GetNames<ProvenancePart>())
        {
            builder.Property<PartOrigin>($"{part}Origin").HasConversion<string>().HasMaxLength(20).IsRequired();
            builder.Property<string?>($"{part}ToolName").HasMaxLength(ProvenanceRules.ToolNameMaxLength);
        }
        builder.Property<string?>("GeneratorPlan").HasMaxLength(ProvenanceRules.GeneratorPlanMaxLength);
        builder.Property<DownloadChannel?>("DownloadChannel").HasConversion<string>().HasMaxLength(20);
    }
}
