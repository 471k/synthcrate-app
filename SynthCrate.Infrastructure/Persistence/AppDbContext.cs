using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Plays;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Infrastructure.Persistence;

/// <summary>
/// One global catalog (P2, Phi 2026-11-24): no tenant filter anywhere. Six entities keep a soft-delete filter
/// (DeletedAt == null), the half of the template's tenant filters that the interim rule keeps (extraction 2.1
/// item 6, open decision E5); while any filter exists the IgnoreQueryFilters() rule applies. Access to an owned
/// row is checked by OwnershipGuard, never by a filter.
/// </summary>
public class AppDbContext(
    DbContextOptions<AppDbContext> options) : IdentityDbContext<IdentityUser>(options), IAppDbContext, IDataProtectionKeyContext
{
    // --- Soft-delete filtered (DeletedAt == null) ---
    public DbSet<Artist> Artists => Set<Artist>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<Track> Tracks => Set<Track>();

    // --- Catalog reference data and moderation signals (no filter) ---
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<ModerationFlag> ModerationFlags => Set<ModerationFlag>();
    public DbSet<ChartSnapshot> ChartSnapshots => Set<ChartSnapshot>();
    public DbSet<ChartSnapshotEntry> ChartSnapshotEntries => Set<ChartSnapshotEntry>();
    public DbSet<StaffPick> StaffPicks => Set<StaffPick>();
    public DbSet<PlayEvent> PlayEvents => Set<PlayEvent>();
    public DbSet<TrackPlayDailyAggregate> TrackPlayDailyAggregates => Set<TrackPlayDailyAggregate>();
    public DbSet<PlayExclusionDailyAggregate> PlayExclusionDailyAggregates => Set<PlayExclusionDailyAggregate>();
    public DbSet<UploadStart> UploadStarts => Set<UploadStart>();
    public DbSet<CreatorLimitOverride> CreatorLimitOverrides => Set<CreatorLimitOverride>();
    public DbSet<AiGenerator> AiGenerators => Set<AiGenerator>();
    public DbSet<AttestationWording> AttestationWordings => Set<AttestationWording>();
    public DbSet<TrackProvenance> TrackProvenances => Set<TrackProvenance>();
    public DbSet<TrackProvenanceHistory> TrackProvenanceHistory => Set<TrackProvenanceHistory>();
    public DbSet<PortfolioImage> PortfolioImages => Set<PortfolioImage>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    // --- Dormant, studio-keyed (extraction 2.1 item 7); PromoCode and StudioCredentialRef keep a soft-delete filter ---
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<Studio> Studios => Set<Studio>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanPrice> PlanPrices => Set<PlanPrice>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionInvoicePayment> SubscriptionInvoicePayments => Set<SubscriptionInvoicePayment>();
    public DbSet<SubscriptionRefund> SubscriptionRefunds => Set<SubscriptionRefund>();
    public DbSet<SubscriptionRevenueEvent> SubscriptionRevenueEvents => Set<SubscriptionRevenueEvent>();
    public DbSet<ReferralCode> ReferralCodes => Set<ReferralCode>();
    public DbSet<ReferralRedemption> ReferralRedemptions => Set<ReferralRedemption>();


    // --- Public reviews (no filter) ---
    public DbSet<Review> Reviews => Set<Review>();

    // --- User-saved images (no filter; owned by SavedPortfolioImage.UserId) ---
    public DbSet<SavedPortfolioImage> SavedPortfolioImages => Set<SavedPortfolioImage>();

    // --- Social verification (no filter; handlers filter by (SubjectType, SubjectId) and check ownership) ---
    public DbSet<SocialAccountLink> SocialAccountLinks => Set<SocialAccountLink>();

    // --- Platform feedback (no filter; owned by SubmitterUserId, admin reads all) ---
    public DbSet<FeedbackReport> FeedbackReports => Set<FeedbackReport>();
    public DbSet<FeedbackMessage> FeedbackMessages => Set<FeedbackMessage>();

    // --- Help search analytics (soft-delete filtered; admin aggregate read via IgnoreQueryFilters) ---
    public DbSet<HelpSearchLog> HelpSearchLogs => Set<HelpSearchLog>();

    // --- Onboarding tour completion (no filter; per user) ---
    public DbSet<UserOnboardingState> UserOnboardingStates => Set<UserOnboardingState>();

    // --- Structured audit log (no filter; admin-only reads) ---
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();
    public DbSet<StudioCredentialRef> StudioCredentialRefs => Set<StudioCredentialRef>();

    // --- Trust & safety conduct reports (no filter; readability decided by ConductReport.IsReadableBy) ---
    public DbSet<ConductReport> ConductReports => Set<ConductReport>();

    // --- Traffic analytics (no filter; admin-only reads) ---
    public DbSet<TrafficEvent> TrafficEvents => Set<TrafficEvent>();
    public DbSet<TrafficDailyAggregate> TrafficDailyAggregates => Set<TrafficDailyAggregate>();

    // --- Public reference data (no filter) ---
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

    // --- ASP.NET Core Data Protection key ring (no filter; shared by every API replica;
    //     see DataProtectionExtensions) ---
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // See UtcDateTimeConverter — keeps API timestamps consistently UTC ('Z')
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcNullableDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // The template's filters were `StudioId == tenant.StudioId && DeletedAt == null`; the tenant half is gone (P2)
        // and the DeletedAt half stays as the interim soft-delete rule (2.1 item 6, E5).
        builder.Entity<PromoCode>().HasQueryFilter(p => p.DeletedAt == null);
        builder.Entity<Artist>().HasQueryFilter(a => a.DeletedAt == null);
        // Catalog (risk-areas P1): the same soft-delete rule (Decisions Log 2026-11-27); visibility is CatalogVisibility.
        builder.Entity<Release>().HasQueryFilter(r => r.DeletedAt == null);
        builder.Entity<Track>().HasQueryFilter(t => t.DeletedAt == null);
        builder.Entity<PortfolioImage>().HasQueryFilter(p => p.DeletedAt == null);
        builder.Entity<NotificationLog>().HasQueryFilter(n => n.DeletedAt == null);
        builder.Entity<HelpSearchLog>().HasQueryFilter(h => h.DeletedAt == null);

        builder.Entity<SavedPortfolioImage>(b =>
        {
            b.ToTable("saved_portfolio_images");
            b.HasKey(s => s.Id);
            b.Property(s => s.SavedAt).IsRequired();
            // One save per user per image — enforced by unique index
            b.HasIndex(s => new { s.UserId, s.PortfolioImageId }).IsUnique();
            b.HasOne(s => s.PortfolioImage)
             .WithMany()
             .HasForeignKey(s => s.PortfolioImageId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Review>(entity =>
        {
            entity.HasKey(r => r.Id);

            entity.Property(r => r.AuthorName).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Body).HasMaxLength(2000).IsRequired();
            entity.Property(r => r.Rating).IsRequired();

            // No HasQueryFilter — reviews are public data.
            entity.HasIndex(r => r.ArtistId);
            entity.HasIndex(r => r.PortfolioImageId);
            // One review per author per target. The template keyed artist reviews on a completed appointment; that
            // went with P1. MySQL treats NULL as distinct in composite unique indexes, so artist-review rows
            // (PortfolioImageId null) and portfolio-image rows (ArtistId null) never collide.
            entity.HasIndex(r => new { r.AuthorUserId, r.ArtistId }).IsUnique();
            entity.HasIndex(r => new { r.AuthorUserId, r.PortfolioImageId }).IsUnique();

            entity.HasOne<PortfolioImage>()
                  .WithMany()
                  .HasForeignKey(r => r.PortfolioImageId)
                  .OnDelete(DeleteBehavior.Cascade)
                  .IsRequired(false);
        });

        builder.Entity<FeedbackReport>(entity =>
        {
            entity.HasKey(r => r.Id);

            entity.Property(r => r.SubmitterRole).HasMaxLength(20).IsRequired();
            entity.Property(r => r.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(r => r.Title).HasMaxLength(150).IsRequired();
            entity.Property(r => r.Body).HasMaxLength(2000).IsRequired();
            entity.Property(r => r.AdminNote).HasMaxLength(1000);

            entity.Property(r => r.AttachmentUrls)
                  .HasConversion(
                      v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                      v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                  .HasColumnType("json");

            // No HasQueryFilter — the admin reads every report; a submitter reads their own (FeedbackAccessGuard).
            entity.HasIndex(r => r.SubmitterUserId);
            entity.HasIndex(r => r.Status);
            entity.HasIndex(r => r.CreatedAt);

            entity.HasMany(r => r.Messages)
                  .WithOne()
                  .HasForeignKey(m => m.FeedbackReportId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FeedbackMessage>(entity =>
        {
            entity.HasKey(m => m.Id);

            entity.Property(m => m.AuthorRole).HasMaxLength(20).IsRequired();
            entity.Property(m => m.Body).HasMaxLength(2000).IsRequired();

            // No HasQueryFilter — child of a non-tenant entity, same as FeedbackReport itself.
            entity.HasIndex(m => m.FeedbackReportId);
        });

        builder.Entity<UserOnboardingState>(entity =>
        {
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Role).HasMaxLength(20).IsRequired();

            // No HasQueryFilter — state belongs to the user.
            entity.HasIndex(u => new { u.UserId, u.Role }).IsUnique();
        });

        builder.Entity<AuditLogEntry>(entity =>
        {
            entity.HasKey(a => a.Id);

            entity.Property(a => a.ActorRole).HasMaxLength(20).IsRequired();
            entity.Property(a => a.Action).HasMaxLength(100).IsRequired();
            entity.Property(a => a.TargetType).HasMaxLength(50).IsRequired();
            entity.Property(a => a.Metadata).HasColumnType("json").IsRequired();

            // No HasQueryFilter: only the admin reads the log (GetAuditLogHandler).
            entity.HasIndex(a => a.Action);
            entity.HasIndex(a => a.CreatedAt);
            entity.HasIndex(a => new { a.TargetType, a.TargetId });
        });

        builder.Entity<StudioCredentialRef>(entity =>
        {
            entity.Property(c => c.Provider).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(c => c.SecretPath).HasMaxLength(400).IsRequired();
            // Dormant studio key (2.1 item 7): one pointer per (studio, provider).
            entity.HasIndex(c => new { c.StudioId, c.Provider }).IsUnique();
        });
        builder.Entity<StudioCredentialRef>()
            .HasQueryFilter(c => c.DeletedAt == null);


        builder.Entity<ConductReport>(entity =>
        {
            entity.ToTable("conduct_reports");
            entity.HasKey(r => r.Id);

            entity.Property(r => r.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(r => r.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(r => r.Reason).HasMaxLength(2000).IsRequired();
            entity.Property(r => r.ReporterName).HasMaxLength(200).IsRequired();
            entity.Property(r => r.ResolutionNote).HasMaxLength(2000);

            // Same JSON column conversion as FeedbackReport.AttachmentUrls above.
            entity.Property(r => r.AttachmentUrls)
                  .HasConversion(
                      v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                      v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                  .HasColumnType("json");

            // No HasQueryFilter — who may read a report is decided by ConductReport.IsReadableBy.
            entity.HasIndex(r => r.ArtistId);
            entity.HasIndex(r => r.Status);
        });

        // Last, so it sees every table: snake_case names everywhere (Phi, 2026-11-27). The framework map goes first so
        // Identity gets readable names instead of the naive asp_net_* conversion.
        TableNaming.MapFrameworkTables(builder);
        TableNaming.ApplySnakeCase(builder);
    }
}
