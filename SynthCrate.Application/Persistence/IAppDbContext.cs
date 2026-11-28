using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Plays;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Persistence;

/// <summary>
/// One global catalog (P2): no tenant filter on any set. The entities marked "soft-delete filtered" carry only
/// DeletedAt == null (extraction 2.1 item 6); access to an owned row is checked with OwnershipGuard.
/// </summary>
public interface IAppDbContext
{
    // Soft-delete filtered
    DbSet<Artist> Artists { get; }
    DbSet<Release> Releases { get; }
    DbSet<Track> Tracks { get; }

    // Catalog reference data and moderation signals — no filter
    DbSet<Genre> Genres { get; }
    DbSet<ModerationFlag> ModerationFlags { get; }
    DbSet<SynthCrate.Domain.AiDetection.TrackAiScan> TrackAiScans { get; }
    DbSet<SlugRedirect> SlugRedirects { get; }
    DbSet<ChartSnapshot> ChartSnapshots { get; }
    DbSet<ChartSnapshotEntry> ChartSnapshotEntries { get; }
    DbSet<StaffPick> StaffPicks { get; }
    DbSet<PlayEvent> PlayEvents { get; }
    DbSet<TrackPlayDailyAggregate> TrackPlayDailyAggregates { get; }
    DbSet<PlayExclusionDailyAggregate> PlayExclusionDailyAggregates { get; }
    DbSet<UploadStart> UploadStarts { get; }
    DbSet<CreatorLimitOverride> CreatorLimitOverrides { get; }
    DbSet<AiGenerator> AiGenerators { get; }
    DbSet<AttestationWording> AttestationWordings { get; }
    DbSet<TrackProvenance> TrackProvenances { get; }
    DbSet<TrackProvenanceHistory> TrackProvenanceHistory { get; }
    DbSet<PortfolioImage> PortfolioImages { get; }
    DbSet<NotificationLog> NotificationLogs { get; }

    // Dormant, studio-keyed (extraction 2.1 item 7). PromoCode is soft-delete filtered.
    DbSet<PromoCode> PromoCodes { get; }
    DbSet<Studio> Studios { get; }
    DbSet<Plan> Plans { get; }
    DbSet<PlanPrice> PlanPrices { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<SubscriptionInvoicePayment> SubscriptionInvoicePayments { get; }
    DbSet<SubscriptionRefund> SubscriptionRefunds { get; }
    DbSet<SubscriptionRevenueEvent> SubscriptionRevenueEvents { get; }
    DbSet<ReferralCode> ReferralCodes { get; }
    DbSet<ReferralRedemption> ReferralRedemptions { get; }

    // Public reviews — no filter
    DbSet<Review> Reviews { get; }

    // User-saved portfolio images — no filter; owned by UserId
    DbSet<SavedPortfolioImage> SavedPortfolioImages { get; }

    // Social verification — no filter; handlers check ownership of the subject artist (see AppDbContext)
    DbSet<SocialAccountLink> SocialAccountLinks { get; }

    // Platform feedback — no filter; the submitter reads their own, the admin reads all
    DbSet<FeedbackReport> FeedbackReports { get; }
    DbSet<FeedbackMessage> FeedbackMessages { get; }

    // Help search analytics — soft-delete filtered; admin aggregate reads via IgnoreQueryFilters
    DbSet<HelpSearchLog> HelpSearchLogs { get; }

    // Onboarding tour completion — no filter; per user
    DbSet<UserOnboardingState> UserOnboardingStates { get; }

    // Structured audit log — no filter; admin-only reads
    DbSet<AuditLogEntry> AuditLogEntries { get; }

    // Dormant POK credential pointer, studio-keyed; soft-delete filtered
    DbSet<StudioCredentialRef> StudioCredentialRefs { get; }

    // Content reports and moderation (risk-areas P5) — no filter; only admins read reports and decisions.
    DbSet<ContentReport> ContentReports { get; }
    DbSet<SynthCrate.Domain.Moderation.ModerationDecision> ModerationDecisions { get; }
    DbSet<SynthCrate.Domain.Moderation.ModerationAppeal> ModerationAppeals { get; }
    DbSet<SynthCrate.Domain.Moderation.ModerationNote> ModerationNotes { get; }
    DbSet<SynthCrate.Domain.Moderation.ProtectedName> ProtectedNames { get; }

    // Traffic analytics — no filter; admin-only reads
    DbSet<TrafficEvent> TrafficEvents { get; }
    DbSet<TrafficDailyAggregate> TrafficDailyAggregates { get; }

    // Public reference data — no filter (a central-bank rate belongs to no one)
    DbSet<ExchangeRate> ExchangeRates { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
