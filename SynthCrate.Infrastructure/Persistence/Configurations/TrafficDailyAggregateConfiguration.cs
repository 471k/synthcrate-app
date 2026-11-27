using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

public class TrafficDailyAggregateConfiguration : IEntityTypeConfiguration<TrafficDailyAggregate>
{
    public void Configure(EntityTypeBuilder<TrafficDailyAggregate> builder)
    {
        builder.ToTable("traffic_daily_aggregates");
        builder.HasKey(t => t.Id).HasName("pk_traffic_daily_aggregates");

        builder.Property(t => t.Role).HasMaxLength(20);
        builder.Property(t => t.CountryCode).HasMaxLength(2);
        builder.Property(t => t.VisitCount).IsRequired();
        builder.Property(t => t.UniqueVisitorCount).IsRequired();

        // No HasQueryFilter, same as TrafficEvent. Unique so TrafficRollupJob can safely upsert one row per
        // (Date, Role, CountryCode).
        builder.HasIndex(t => new { t.Date, t.Role, t.CountryCode })
               .IsUnique()
               .HasDatabaseName("ix_traffic_daily_aggregates_bucket");
    }
}
