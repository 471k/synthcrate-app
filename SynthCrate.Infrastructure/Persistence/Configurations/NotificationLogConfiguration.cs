using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

public class NotificationLogConfiguration : AuditedEntityConfiguration<NotificationLog>
{
    protected override string TableName => "notification_logs";

    public override void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        base.Configure(builder);

        builder.Property(n => n.Channel)
               .HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(n => n.RecipientType)
               .HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(n => n.Subject).HasMaxLength(500);
        builder.Property(n => n.Body).HasColumnType("text").IsRequired();

        builder.HasIndex(n => new { n.RecipientType, n.RecipientId, n.CreatedAt })
               .HasDatabaseName("ix_notification_logs_recipient_created_at");

        builder.HasIndex(n => n.SentAt)
               .HasDatabaseName("ix_notification_logs_sent_at");
    }
}
