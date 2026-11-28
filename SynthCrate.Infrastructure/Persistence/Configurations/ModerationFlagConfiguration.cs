using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Moderation flags (risk-areas P1.5; the admin queue on top of them is P5).</summary>
public class ModerationFlagConfiguration : IEntityTypeConfiguration<ModerationFlag>
{
    public void Configure(EntityTypeBuilder<ModerationFlag> builder)
    {
        builder.ToTable("moderation_flags");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Type).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(f => f.TargetType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(f => f.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(f => f.Detail).HasMaxLength(1000).IsRequired();
        builder.Property(f => f.CreatedAt).IsRequired();

        builder.HasIndex(f => new { f.TargetType, f.TargetId }).HasDatabaseName("ix_moderation_flags_target");
        builder.HasIndex(f => new { f.Status, f.CreatedAt }).HasDatabaseName("ix_moderation_flags_status_created_at");
    }
}
