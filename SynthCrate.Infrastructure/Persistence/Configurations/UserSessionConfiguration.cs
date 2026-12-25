using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>Sign-in sessions (D68, SE1). No query filter: ended rows are read on purpose, and every read names the user.</summary>
public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.TokenHash).HasMaxLength(UserSession.TokenHashLength).IsRequired();
        builder.Property(s => s.PreviousTokenHash).HasMaxLength(UserSession.TokenHashLength);
        builder.Property(s => s.EndReason).HasConversion<string>().HasMaxLength(30);
        builder.Property(s => s.DeviceLabel).HasMaxLength(UserSession.DeviceLabelMaxLength);
        builder.HasIndex(s => new { s.UserId, s.EndedAt }).HasDatabaseName("ix_user_sessions_user_id_ended_at");
    }
}
