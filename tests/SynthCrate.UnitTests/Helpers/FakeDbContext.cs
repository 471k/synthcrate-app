using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Plays;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.UnitTests.Helpers;

public sealed class FakeDbContext(DbContextOptions<FakeDbContext> options)
    : DbContext(options), IAppDbContext
{
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<Artist> Artists => Set<Artist>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<ModerationFlag> ModerationFlags => Set<ModerationFlag>();
    public DbSet<SynthCrate.Domain.AiDetection.TrackAiScan> TrackAiScans => Set<SynthCrate.Domain.AiDetection.TrackAiScan>();
    public DbSet<SlugRedirect> SlugRedirects => Set<SlugRedirect>();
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
    public DbSet<Studio> Studios => Set<Studio>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanPrice> PlanPrices => Set<PlanPrice>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionInvoicePayment> SubscriptionInvoicePayments => Set<SubscriptionInvoicePayment>();
    public DbSet<SubscriptionRefund> SubscriptionRefunds => Set<SubscriptionRefund>();
    public DbSet<SubscriptionRevenueEvent> SubscriptionRevenueEvents => Set<SubscriptionRevenueEvent>();
    public DbSet<ReferralCode> ReferralCodes => Set<ReferralCode>();
    public DbSet<ReferralRedemption> ReferralRedemptions => Set<ReferralRedemption>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<SavedPortfolioImage> SavedPortfolioImages => Set<SavedPortfolioImage>();
    public DbSet<SocialAccountLink> SocialAccountLinks => Set<SocialAccountLink>();
    public DbSet<FeedbackReport> FeedbackReports => Set<FeedbackReport>();
    public DbSet<FeedbackMessage> FeedbackMessages => Set<FeedbackMessage>();
    public DbSet<HelpSearchLog> HelpSearchLogs => Set<HelpSearchLog>();
    public DbSet<UserOnboardingState> UserOnboardingStates => Set<UserOnboardingState>();
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();
    public DbSet<TrafficEvent> TrafficEvents => Set<TrafficEvent>();
    public DbSet<TrafficDailyAggregate> TrafficDailyAggregates => Set<TrafficDailyAggregate>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<StudioCredentialRef> StudioCredentialRefs => Set<StudioCredentialRef>();
    public DbSet<ContentReport> ContentReports => Set<ContentReport>();
    public DbSet<SynthCrate.Domain.Moderation.ModerationDecision> ModerationDecisions => Set<SynthCrate.Domain.Moderation.ModerationDecision>();
    public DbSet<SynthCrate.Domain.Moderation.ModerationAppeal> ModerationAppeals => Set<SynthCrate.Domain.Moderation.ModerationAppeal>();
    public DbSet<SynthCrate.Domain.Moderation.ModerationNote> ModerationNotes => Set<SynthCrate.Domain.Moderation.ModerationNote>();
    public DbSet<SynthCrate.Domain.Moderation.ProtectedName> ProtectedNames => Set<SynthCrate.Domain.Moderation.ProtectedName>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AttestationWording>().HasKey(w => w.Version);
        modelBuilder.Entity<AttestationWording>().Property(w => w.Version).ValueGeneratedNever();
        modelBuilder.Entity<AiGenerator>().Ignore(g => g.IsOther);
        modelBuilder.Entity<TrackProvenance>().HasKey(p => p.TrackId);
        modelBuilder.Entity<SynthCrate.Domain.Plays.TrackPlayDailyAggregate>().HasKey(a => new { a.TrackId, a.Date });
        modelBuilder.Entity<SynthCrate.Domain.Plays.PlayExclusionDailyAggregate>().HasKey(a => new { a.TrackId, a.Date, a.Reason });
        modelBuilder.Entity<SynthCrate.Domain.Charts.ChartSnapshotEntry>().HasKey(e => new { e.SnapshotId, e.Rank });
        modelBuilder.Entity<SynthCrate.Domain.Charts.ChartSnapshotEntry>().Property(e => e.Rank).ValueGeneratedNever();
        modelBuilder.Entity<SynthCrate.Domain.Charts.ChartSnapshot>().HasMany(s => s.Entries).WithOne().HasForeignKey(e => e.SnapshotId);
        modelBuilder.Entity<Track>()
            .HasOne(t => t.Provenance)
            .WithOne()
            .HasForeignKey<TrackProvenance>(p => p.TrackId);

        modelBuilder.Entity<Studio>()
            .HasOne(s => s.Subscription)
            .WithOne(sub => sub.Studio)
            .HasForeignKey<Subscription>(sub => sub.StudioId);

        modelBuilder.Entity<ReferralCode>()
            .HasOne(r => r.Studio)
            .WithMany()
            .HasForeignKey(r => r.StudioId);

        modelBuilder.Entity<ReferralCode>()
            .HasMany(r => r.Redemptions)
            .WithOne()
            .HasForeignKey(rr => rr.ReferralCodeId);

        modelBuilder.Entity<PortfolioImage>()
            .HasOne(p => p.Artist)
            .WithMany(a => a.Portfolio)
            .HasForeignKey(p => p.ArtistId);

        modelBuilder.Entity<Review>()
            .HasOne<PortfolioImage>()
            .WithMany()
            .HasForeignKey(r => r.PortfolioImageId)
            .IsRequired(false);

        modelBuilder.Entity<SavedPortfolioImage>()
            .HasOne(s => s.PortfolioImage)
            .WithMany()
            .HasForeignKey(s => s.PortfolioImageId);

        modelBuilder.Entity<FeedbackReport>()
            .HasMany(r => r.Messages)
            .WithOne()
            .HasForeignKey(m => m.FeedbackReportId);
    }

    public static FakeDbContext Create() => Create(Guid.NewGuid().ToString());

    public static FakeDbContext Create(string databaseName) =>
        new(new DbContextOptionsBuilder<FakeDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options);
}
