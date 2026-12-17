using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Tracks (risk-areas P1.1). Slugs are unique across every track, soft-deleted ones included.</summary>
public class TrackConfiguration : AuditedEntityConfiguration<Track>
{
    protected override string TableName => "tracks";

    public override void Configure(EntityTypeBuilder<Track> builder)
    {
        base.Configure(builder);

        builder.Property(t => t.Title).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Slug).HasMaxLength(80).IsRequired();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(t => t.PreviousStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.OriginalObjectKey).HasMaxLength(300);
        builder.Property(t => t.OriginalContentType).HasMaxLength(100);
        builder.Property(t => t.OriginalSha256).HasMaxLength(64).IsFixedLength();
        // PD140: the preview clip's key, server-built (audio/preview/{trackId}/{uuid}.m4a).
        builder.Property(t => t.PreviewObjectKey).HasMaxLength(256);
        builder.Property(t => t.FailureReason).HasMaxLength(500);
        builder.Property(t => t.HiddenReason).HasMaxLength(500);
        builder.Property(t => t.PublishBlockedReason).HasMaxLength(300);
        builder.Property(t => t.AiScoreHiddenReason).HasMaxLength(300);

        builder.HasOne(t => t.Release)
               .WithMany(r => r.Tracks)
               .HasForeignKey(t => t.ReleaseId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(t => t.Artist)
               .WithMany()
               .HasForeignKey(t => t.ArtistId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Genre>()
               .WithMany()
               .HasForeignKey(t => t.GenreId)
               .OnDelete(DeleteBehavior.SetNull);
        // D50 GS1: the optional sub-genre. Restrict: a genre is switched off, never deleted (GS2).
        builder.HasOne<Genre>()
               .WithMany()
               .HasForeignKey(t => t.SubGenreId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => t.Slug).IsUnique().HasDatabaseName("ix_tracks_slug");
        // D53 (DS2): catalog search by title.
        builder.HasIndex(t => t.Title).IsFullText().HasDatabaseName("ftx_tracks_title");
        builder.HasIndex(t => t.ReleaseId).HasDatabaseName("ix_tracks_release_id");
        builder.HasIndex(t => t.ArtistId).HasDatabaseName("ix_tracks_artist_id");
        builder.HasIndex(t => t.GenreId).HasDatabaseName("ix_tracks_genre_id");
        builder.HasIndex(t => t.SubGenreId).HasDatabaseName("ix_tracks_sub_genre_id");
        builder.HasIndex(t => t.Status).HasDatabaseName("ix_tracks_status");
        // Identical-file detection (P3.2): not unique, a cross-creator duplicate may be allowed by config.
        builder.HasIndex(t => t.OriginalSha256).HasDatabaseName("ix_tracks_original_sha256");
    }
}
