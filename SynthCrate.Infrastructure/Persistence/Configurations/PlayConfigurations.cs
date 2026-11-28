using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>
/// Play events (risk-areas P4.3). Indexed for the sweep's look-backs (track, device, IP prefix and listener by time),
/// the unprocessed queue, and the idempotency key <c>(ClientEventId, TrackId)</c>. Hashes are 64 hex characters.
/// </summary>
public class PlayEventConfiguration : IEntityTypeConfiguration<PlayEvent>
{
    public void Configure(EntityTypeBuilder<PlayEvent> builder)
    {
        builder.ToTable("play_events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.DeviceHash).HasMaxLength(64).IsRequired();
        builder.Property(e => e.IpPrefixHash).HasMaxLength(64).IsRequired();
        builder.Property(e => e.UaClass).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.ExclusionReason).HasConversion<string>().HasMaxLength(40);

        builder.HasOne<Track>().WithMany().HasForeignKey(e => e.TrackId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => new { e.TrackId, e.ReceivedAt }).HasDatabaseName("ix_play_events_track_id_received_at");
        builder.HasIndex(e => new { e.DeviceHash, e.ReceivedAt }).HasDatabaseName("ix_play_events_device_hash_received_at");
        builder.HasIndex(e => new { e.IpPrefixHash, e.ReceivedAt }).HasDatabaseName("ix_play_events_ip_prefix_hash_received_at");
        builder.HasIndex(e => new { e.ListenerUserId, e.ReceivedAt }).HasDatabaseName("ix_play_events_listener_user_id_received_at");
        builder.HasIndex(e => e.ProcessedAt).HasDatabaseName("ix_play_events_processed_at");
        builder.HasIndex(e => new { e.ClientEventId, e.TrackId }).IsUnique().HasDatabaseName("ix_play_events_client_event_id_track_id");
    }
}

public class TrackPlayDailyAggregateConfiguration : IEntityTypeConfiguration<TrackPlayDailyAggregate>
{
    public void Configure(EntityTypeBuilder<TrackPlayDailyAggregate> builder)
    {
        builder.ToTable("track_play_daily_aggregates");
        builder.HasKey(a => new { a.TrackId, a.Date });
        builder.HasOne<Track>().WithMany().HasForeignKey(a => a.TrackId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.Date).HasDatabaseName("ix_track_play_daily_aggregates_date");
    }
}

public class PlayExclusionDailyAggregateConfiguration : IEntityTypeConfiguration<PlayExclusionDailyAggregate>
{
    public void Configure(EntityTypeBuilder<PlayExclusionDailyAggregate> builder)
    {
        builder.ToTable("play_exclusion_daily_aggregates");
        builder.Property(a => a.Reason).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.HasKey(a => new { a.TrackId, a.Date, a.Reason });
        builder.HasOne<Track>().WithMany().HasForeignKey(a => a.TrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Chart snapshots (risk-areas P4.6): versioned per type, genre and period; one current per type and genre.</summary>
public class ChartSnapshotConfiguration : IEntityTypeConfiguration<ChartSnapshot>
{
    public void Configure(EntityTypeBuilder<ChartSnapshot> builder)
    {
        builder.ToTable("chart_snapshots");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.ChartType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(s => s.PeriodType).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.HasOne<Genre>().WithMany().HasForeignKey(s => s.GenreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Entries).WithOne().HasForeignKey(e => e.SnapshotId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.ChartType, s.GenreId, s.IsCurrent }).HasDatabaseName("ix_chart_snapshots_chart_type_genre_id_is_current");
        builder.HasIndex(s => new { s.ChartType, s.GenreId, s.PeriodStart, s.Version }).HasDatabaseName("ix_chart_snapshots_chart_type_genre_id_period_start_version");
    }
}

public class ChartSnapshotEntryConfiguration : IEntityTypeConfiguration<ChartSnapshotEntry>
{
    public void Configure(EntityTypeBuilder<ChartSnapshotEntry> builder)
    {
        builder.ToTable("chart_snapshot_entries");
        builder.HasKey(e => new { e.SnapshotId, e.Rank });
        builder.Property(e => e.Score).HasPrecision(18, 4);
        builder.HasOne<Track>().WithMany().HasForeignKey(e => e.TrackId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.TrackId).HasDatabaseName("ix_chart_snapshot_entries_track_id");
    }
}

public class StaffPickConfiguration : IEntityTypeConfiguration<StaffPick>
{
    public void Configure(EntityTypeBuilder<StaffPick> builder)
    {
        builder.ToTable("staff_picks");
        builder.HasKey(p => p.Id);
        builder.HasOne<Track>().WithMany().HasForeignKey(p => p.TrackId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => p.TrackId).IsUnique().HasDatabaseName("ix_staff_picks_track_id");
        builder.HasIndex(p => p.SortOrder).HasDatabaseName("ix_staff_picks_sort_order");
    }
}
