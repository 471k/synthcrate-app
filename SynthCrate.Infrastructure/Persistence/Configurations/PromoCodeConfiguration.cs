using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

public class PromoCodeConfiguration : AuditedEntityConfiguration<PromoCode>
{
    protected override string TableName => "promo_codes";

    public override void Configure(EntityTypeBuilder<PromoCode> builder)
    {
        base.Configure(builder);

        builder.Property(p => p.Code).IsRequired().HasMaxLength(40);
        builder.Property(p => p.AmountFixed).HasColumnType("decimal(18,4)");
        builder.Property(p => p.AmountPercent).HasColumnType("decimal(5,2)");
        builder.Property(p => p.RedemptionCount).HasDefaultValue(0);

        // Dormant studio key (2.1 item 7).
        builder.Property(p => p.StudioId).IsRequired();
        builder.HasIndex(p => new { p.StudioId, p.Code });
    }
}
