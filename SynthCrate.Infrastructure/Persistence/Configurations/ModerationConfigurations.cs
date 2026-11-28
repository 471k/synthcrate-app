using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>
/// Content reports (risk-areas P5.1), adapted in place from the template's conduct reports: the migration renames
/// <c>conduct_reports</c> to <c>content_reports</c>. No query filter: only admins read reports.
/// </summary>
public class ContentReportConfiguration : IEntityTypeConfiguration<ContentReport>
{
    public void Configure(EntityTypeBuilder<ContentReport> builder)
    {
        builder.ToTable("content_reports");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TargetType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(r => r.Reason).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.Priority).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.ReporterName).HasMaxLength(200);
        builder.Property(r => r.ReporterEmail).HasMaxLength(320);
        builder.Property(r => r.ExplanationText).HasMaxLength(2000).IsRequired();
        builder.Property(r => r.ClaimedWorkUrl).HasMaxLength(2000);
        builder.Property(r => r.ImpersonatedPartyName).HasMaxLength(200);
        builder.Property(r => r.SourceIpHash).HasMaxLength(64).IsRequired();
        builder.Property(r => r.DeviceHash).HasMaxLength(64).IsRequired();

        builder.HasIndex(r => new { r.Status, r.Priority, r.CreatedAt }).HasDatabaseName("ix_content_reports_status_priority_created_at");
        builder.HasIndex(r => new { r.TargetType, r.TargetId }).HasDatabaseName("ix_content_reports_target_type_target_id");
        builder.HasIndex(r => r.AssignedAdminId).HasDatabaseName("ix_content_reports_assigned_admin_id");
        builder.HasIndex(r => new { r.ReporterUserId, r.Status }).HasDatabaseName("ix_content_reports_reporter_user_id_status");
        builder.HasIndex(r => new { r.DeviceHash, r.Status }).HasDatabaseName("ix_content_reports_device_hash_status");
    }
}

public class ModerationDecisionConfiguration : IEntityTypeConfiguration<ModerationDecision>
{
    public void Configure(EntityTypeBuilder<ModerationDecision> builder)
    {
        builder.ToTable("moderation_decisions");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.TargetType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(d => d.Action).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(d => d.GroundCode).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(d => d.FactsAndCircumstances).HasMaxLength(4000).IsRequired();
        builder.Property(d => d.TerritorialScope).HasMaxLength(100).IsRequired();
        builder.Property(d => d.StatementOfReasonsSnapshot).HasColumnType("json").IsRequired();
        builder.Property(d => d.RedressInfoText).HasMaxLength(4000).IsRequired();
        builder.Property(d => d.PreviousStatus).HasMaxLength(30);

        builder.HasOne<ContentReport>().WithMany().HasForeignKey(d => d.ReportId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(d => new { d.TargetType, d.TargetId, d.DecidedAt }).HasDatabaseName("ix_moderation_decisions_target_type_target_id_decided_at");
    }
}

public class ModerationAppealConfiguration : IEntityTypeConfiguration<ModerationAppeal>
{
    public void Configure(EntityTypeBuilder<ModerationAppeal> builder)
    {
        builder.ToTable("moderation_appeals");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.AppealText).HasMaxLength(2000).IsRequired();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.OutcomeNote).HasMaxLength(2000);
        builder.HasOne<ModerationDecision>().WithMany().HasForeignKey(a => a.DecisionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.DecisionId).IsUnique().HasDatabaseName("ix_moderation_appeals_decision_id");
        builder.HasIndex(a => new { a.Status, a.AppealedAt }).HasDatabaseName("ix_moderation_appeals_status_appealed_at");
    }
}

public class ModerationNoteConfiguration : IEntityTypeConfiguration<ModerationNote>
{
    public void Configure(EntityTypeBuilder<ModerationNote> builder)
    {
        builder.ToTable("moderation_notes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Text).HasMaxLength(2000).IsRequired();
        builder.HasOne<ContentReport>().WithMany().HasForeignKey(n => n.ReportId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(n => new { n.ReportId, n.CreatedAt }).HasDatabaseName("ix_moderation_notes_report_id_created_at");
    }
}

public class ProtectedNameConfiguration : IEntityTypeConfiguration<ProtectedName>
{
    public void Configure(EntityTypeBuilder<ProtectedName> builder)
    {
        builder.ToTable("protected_names");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.NormalizedName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.DisplayName).HasMaxLength(200).IsRequired();
        builder.HasIndex(p => p.NormalizedName).IsUnique().HasDatabaseName("ix_protected_names_normalized_name");
    }
}
