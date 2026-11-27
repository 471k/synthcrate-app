using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;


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

        builder.HasIndex(a => a.Email)
               .HasDatabaseName("ix_artists_email");

        // One creator profile per account: OwnershipGuard and GetMyArtist resolve "the caller's artist" by UserId.
        // MySQL treats NULLs as distinct, so seed rows with no account don't collide.
        builder.HasIndex(a => a.UserId)
               .IsUnique()
               .HasDatabaseName("ix_artists_user_id");

        builder.HasIndex(a => a.Slug)
               .HasDatabaseName("ix_artists_slug");
    }
}
