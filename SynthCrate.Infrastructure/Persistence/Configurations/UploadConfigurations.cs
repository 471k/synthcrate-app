using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Upload starts (risk-areas P3.1): the issued incoming key and the rolling daily count.</summary>
public class UploadStartConfiguration : IEntityTypeConfiguration<UploadStart>
{
    public void Configure(EntityTypeBuilder<UploadStart> builder)
    {
        builder.ToTable("upload_starts");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.IncomingKey).HasMaxLength(300).IsRequired();

        builder.HasOne<Artist>().WithMany().HasForeignKey(u => u.ArtistId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Track>().WithMany().HasForeignKey(u => u.TrackId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(u => new { u.ArtistId, u.StartedAt }).HasDatabaseName("ix_upload_starts_artist_id_started_at");
        builder.HasIndex(u => new { u.TrackId, u.CompletedAt }).HasDatabaseName("ix_upload_starts_track_id_completed_at");
    }
}

/// <summary>Per-creator upload limit overrides (risk-areas P3.3): one row per creator and limit.</summary>
public class CreatorLimitOverrideConfiguration : IEntityTypeConfiguration<CreatorLimitOverride>
{
    public void Configure(EntityTypeBuilder<CreatorLimitOverride> builder)
    {
        builder.ToTable("creator_limit_overrides");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.LimitKey).HasMaxLength(40).IsRequired();

        builder.HasOne<Artist>().WithMany().HasForeignKey(o => o.ArtistId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => new { o.ArtistId, o.LimitKey }).IsUnique().HasDatabaseName("ix_creator_limit_overrides_artist_id_limit_key");
    }
}
