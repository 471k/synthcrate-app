using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

public class SocialAccountLinkConfiguration : AuditedEntityConfiguration<SocialAccountLink>
{
    protected override string TableName => "social_account_links";

    public override void Configure(EntityTypeBuilder<SocialAccountLink> builder)
    {
        base.Configure(builder);

        builder.Property(s => s.SubjectType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(s => s.Platform).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(s => s.VerificationMethod).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.AlternateExternalUserId).HasMaxLength(64);
        builder.Property(s => s.Handle).HasMaxLength(60).IsRequired();
        builder.Property(s => s.EncryptedToken).HasColumnType("TEXT");
        builder.Property(s => s.PendingVerificationCode).HasMaxLength(32);

        builder.HasIndex(s => new { s.SubjectType, s.SubjectId, s.Platform })
               .IsUnique()
               .HasDatabaseName("ix_social_account_links_subject_platform");

        // No HasOne/WithMany navigation: SubjectId is keyed by SubjectType. No query filter either; handlers filter
        // by (SubjectType, SubjectId) and check ownership with OwnershipGuard (see SocialAccountLink).
    }
}
