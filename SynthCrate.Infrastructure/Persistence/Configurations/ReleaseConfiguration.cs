using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Releases (risk-areas P1.1). Slugs are unique across every release, soft-deleted ones included.</summary>
public class ReleaseConfiguration : AuditedEntityConfiguration<Release>
{
    protected override string TableName => "releases";

    public override void Configure(EntityTypeBuilder<Release> builder)
    {
        base.Configure(builder);

        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Slug).HasMaxLength(80).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.PreviousStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.CoverObjectKey).HasMaxLength(300);
        builder.Property(r => r.HiddenReason).HasMaxLength(500);

        builder.HasOne(r => r.Artist)
               .WithMany()
               .HasForeignKey(r => r.ArtistId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => r.Slug).IsUnique().HasDatabaseName("ix_releases_slug");
        // D53 (DS2): catalog search by title.
        builder.HasIndex(r => r.Title).IsFullText().HasDatabaseName("ftx_releases_title");
        builder.HasIndex(r => r.ArtistId).HasDatabaseName("ix_releases_artist_id");
        builder.HasIndex(r => r.Status).HasDatabaseName("ix_releases_status");
    }
}
