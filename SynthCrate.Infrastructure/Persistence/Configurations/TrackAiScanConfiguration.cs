using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>AI detection scan history (AI detection P1.4). Append-only; enums stored by name.</summary>
public class TrackAiScanConfiguration : IEntityTypeConfiguration<TrackAiScan>
{
    public void Configure(EntityTypeBuilder<TrackAiScan> builder)
    {
        builder.ToTable("track_ai_scans");
        builder.HasKey(s => s.Id);
        builder.Ignore(s => s.IsOpen);

        builder.HasOne<Track>().WithMany().HasForeignKey(s => s.TrackId).OnDelete(DeleteBehavior.Cascade);

        builder.Property(s => s.Trigger).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(s => s.Prediction).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.Vendor).HasMaxLength(32).IsRequired();
        builder.Property(s => s.VendorModelVersion).HasMaxLength(64);
        builder.Property(s => s.AudioSource).HasMaxLength(16);
        builder.Property(s => s.MostLikelyGenerator).HasMaxLength(64);
        builder.Property(s => s.FailureCode).HasMaxLength(48);
        // mediumtext, not text: MySQL text holds 65,535 bytes, one short of the 64 KiB cap even in ASCII.
        builder.Property(s => s.VendorResponseJson).HasColumnType("mediumtext");

        builder.Property(s => s.DurationSeconds).HasPrecision(8, 2);
        builder.Property(s => s.AnalyzedDurationSeconds).HasPrecision(8, 2);
        builder.Property(s => s.ProbabilityAi).HasPrecision(5, 2);
        builder.Property(s => s.Confidence).HasPrecision(5, 2);
        builder.Property(s => s.VocalsAiProbability).HasPrecision(5, 2);
        builder.Property(s => s.InstrumentalAiProbability).HasPrecision(5, 2);
        builder.Property(s => s.MeanWindowAiScore).HasPrecision(5, 2);

        builder.HasIndex(s => new { s.TrackId, s.Status, s.CompletedAt }).HasDatabaseName("ix_track_ai_scans_track_status_completed_at");
        builder.HasIndex(s => new { s.Status, s.Priority, s.RequestedAt }).HasDatabaseName("ix_track_ai_scans_status_priority_requested_at");
    }
}
