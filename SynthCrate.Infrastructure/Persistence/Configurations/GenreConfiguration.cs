using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Genres (risk-areas P1.1).</summary>
public class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder)
    {
        builder.ToTable("genres");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
        builder.Property(g => g.Slug).HasMaxLength(80).IsRequired();

        builder.HasOne<Genre>()
               .WithMany()
               .HasForeignKey(g => g.ParentGenreId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(g => g.Slug).IsUnique().HasDatabaseName("ix_genres_slug");
        builder.HasIndex(g => g.ParentGenreId).HasDatabaseName("ix_genres_parent_genre_id");
    }
}
