using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Application.Artists;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;


namespace SynthCrate.Infrastructure.Persistence.Configurations;

public class ArtistConfiguration : AuditedEntityConfiguration<Artist>
{
    protected override string TableName => "artists";

    public override void Configure(EntityTypeBuilder<Artist> builder)
    {
        base.Configure(builder);

        builder.Property(a => a.FirstName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.LastName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Email).HasMaxLength(256).IsRequired();

        builder.Property(a => a.Slug).HasMaxLength(60).IsRequired(false);
        builder.Property(a => a.Bio).HasMaxLength(2000);
        builder.Property(a => a.IsActive).HasDefaultValue(true);
        builder.Property(a => a.AvatarUrl).HasMaxLength(512).IsRequired(false);
        // D16 CP2: the header image's public URL. ProfileImageUrl keeps its longtext column (no data change in D16).
        builder.Property(a => a.HeaderImageUrl).HasMaxLength(512).IsRequired(false);

        // Risk-areas P1.1: suspension, upload trust tier and the detached state after account deletion.
        builder.Property(a => a.SuspensionReason).HasMaxLength(500);
        // The database default fills the column for rows that existed before it; the sentinel makes EF always send
        // the CLR value, so a new row's tier is never left to the default by accident.
        builder.Property(a => a.UploadTrustTier).HasConversion<string>().HasMaxLength(20)
               .HasDefaultValue(UploadTrustTier.New).HasSentinel((UploadTrustTier)(-1));
        builder.HasIndex(a => a.SuspendedAt).HasDatabaseName("ix_artists_suspended_at");

        builder.HasIndex(a => a.Email)
               .HasDatabaseName("ix_artists_email");

        // One creator profile per account: OwnershipGuard and GetMyArtist resolve "the caller's artist" by UserId.
        // MySQL treats NULLs as distinct, so seed rows with no account don't collide.
        builder.HasIndex(a => a.UserId)
               .IsUnique()
               .HasDatabaseName("ix_artists_user_id");

        // Public addresses are unique and permanent: soft-deleted profiles keep theirs reserved, so the index is not
        // filtered (Phi, 2026-11-27). MySQL treats NULLs as distinct, so profiles without a slug don't collide.
        builder.HasIndex(a => a.Slug)
               .IsUnique()
               .HasDatabaseName(ArtistSlugHelper.SlugIndexName);

        // D53 (DS2): catalog search by name. Never the email.
        builder.HasIndex(a => new { a.FirstName, a.LastName }).IsFullText().HasDatabaseName("ftx_artists_name");
    }
}
