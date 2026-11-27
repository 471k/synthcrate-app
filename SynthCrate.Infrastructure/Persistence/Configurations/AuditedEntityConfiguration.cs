using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Table, key and timestamps for an <see cref="AuditedEntity"/>. No studio column (P2).</summary>
public abstract class AuditedEntityConfiguration<T> : IEntityTypeConfiguration<T>
    where T : AuditedEntity
{
    protected abstract string TableName { get; }

    public virtual void Configure(EntityTypeBuilder<T> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(e => e.Id).HasName($"pk_{TableName}");
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();
    }
}
