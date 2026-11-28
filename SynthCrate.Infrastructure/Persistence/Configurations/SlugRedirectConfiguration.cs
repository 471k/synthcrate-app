using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Old public slugs that 301 to the current one (risk-areas P6.1); one row per type and old slug.</summary>
public class SlugRedirectConfiguration : IEntityTypeConfiguration<SlugRedirect>
{
    public void Configure(EntityTypeBuilder<SlugRedirect> builder)
    {
        builder.ToTable("slug_redirects");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TargetType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.OldSlug).HasMaxLength(120).IsRequired();
        builder.HasIndex(r => new { r.TargetType, r.OldSlug }).IsUnique().HasDatabaseName("ix_slug_redirects_target_type_old_slug");
        builder.HasIndex(r => r.TargetId).HasDatabaseName("ix_slug_redirects_target_id");
    }
}
