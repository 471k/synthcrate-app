# Database Instructions — MySQL 8.4 + EF Core

> Load this file when working on entities, migrations, DbContext,
> or anything in `SynthCrate.Infrastructure/Persistence/`.

Rewritten in the extraction (2026-11-26). The template's version described a multi-tenant tattoo-studio schema
(tenant filters on every studio-owned row, appointments, clients, designs, deposits, per-studio currency); none of
that exists here. SynthCrate has **one global catalog**: no row is scoped to a tenant, and who may act on a row is
decided by `OwnershipGuard` (backend.md, "Ownership").

---

## DbContext

`AppDbContext` (Identity + the app's entities) takes only its options; it has no tenant or user dependency, so a
query means the same thing whoever runs it.

| Group | Entities |
|---|---|
| Catalog and people | `Artist` (the creator's profile, `UserId` is its owner), `PortfolioImage`, `SocialAccountLink` (artist subject only), `Review` (artist or portfolio image), `SavedPortfolioImage` |
| Trust and support | `ConductReport` (about an artist), `FeedbackReport` + `FeedbackMessage` (bug reports, ideas, support threads), `AuditLogEntry` |
| Product plumbing | `NotificationLog`, `HelpSearchLog`, `UserOnboardingState`, `TrafficEvent`, `TrafficDailyAggregate`, `Plan`, `PlanPrice` |
| Dormant, studio-keyed (architecture.md, "Feature switches") | `Studio`, `Subscription`, `SubscriptionInvoicePayment`, `SubscriptionRefund`, `SubscriptionRevenueEvent`, `PromoCode`, `ReferralCode`, `ReferralRedemption`, `StudioCredentialRef` |
| Infrastructure | `ExchangeRate` (dormant Payments' lek display), `DataProtectionKey` |

`Studio` has no endpoints. It stays because the dormant modules key on it (extraction 2.1 item 7).

## Query filters: soft delete only

Six entities carry a global filter, and each filter is **only** `DeletedAt == null`: `Artist`, `PortfolioImage`,
`NotificationLog`, `HelpSearchLog`, `PromoCode`, `StudioCredentialRef`. The template's tenant half of every filter
went with tenancy. **Decided 2026-11-27 (E5): soft delete stays a non-tenant `DeletedAt` global filter**, not an
explicit part of each visibility rule (Decisions Log).

While any filter exists, **every `IgnoreQueryFilters()` call is a decision**: it says "this read also sees
soft-deleted rows". Each one is listed in `architecture.md`, "IgnoreQueryFilters() approved usages", with why.
EF applies a related entity's filter even through `Include()` from an unfiltered parent, so a soft-deleted
`Artist` disappears from every navigation unless the read opts out.

## Base entity

Entities that need the common columns derive from `AuditedEntity` (renamed from the template's `TenantEntity`,
without its `StudioId`):

```csharp
// Domain/Entities/AuditedEntity.cs
public abstract class AuditedEntity
{
    public Guid      Id        { get; init; } = Guid.NewGuid();
    public DateTime  CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime  UpdatedAt { get; set; }  = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
}
```

A dormant entity that derived from `TenantEntity` (`PromoCode`, `StudioCredentialRef`) now declares its own
`StudioId` property, with no filter on it.

---

## Data Protection Keys

- **`DataProtectionKeys`** — global: ASP.NET Core's key ring, shared by every API replica
  (`AddSharedDataProtection`, application name `SynthCrate`). It signs Identity's password-reset,
  set-password and email-confirmation tokens.
- **Why it's in the database:** with in-memory keys, a link only works on the pod that issued it, and every
  deploy invalidates all outstanding links. `Program.cs` refuses to start if the key repository isn't this
  table (`EnsureSharedKeyRepository`).
- **Operations:** never truncate the table and never change the application name; either one
  invalidates every outstanding link. The rows hold the key XML unencrypted at rest, so database
  access is the security boundary.

---

## Entity Configuration Pattern

Never put EF attributes on domain entities. Use `IEntityTypeConfiguration`.

```csharp
// Infrastructure/Persistence/Configurations/ArtistConfiguration.cs
public class ArtistConfiguration : AuditedEntityConfiguration<Artist>
{
    protected override string TableName => "artists";

    public override void Configure(EntityTypeBuilder<Artist> builder)
    {
        base.Configure(builder);
        builder.HasIndex(a => a.UserId).IsUnique().HasDatabaseName("ix_artists_user_id"); // one profile per user
        builder.HasIndex(a => a.Slug).HasDatabaseName("ix_artists_slug");
    }
}
```

Every foreign key has an index (the fresh baseline was checked for it). **Known gap, inherited:** `ix_artists_slug`
is not unique. The public address's uniqueness is checked in code (`ArtistSlugHelper`, `UpdateArtistCommand`), so
two simultaneous saves of the same slug could both pass. **Decided 2026-11-27, not yet built:** a unique index, with
soft-deleted slugs staying reserved (the helper already counts them). **Also decided, not yet applied:** all table
names become snake_case when the baseline is regenerated.

---

## Naming Conventions (MySQL)

| Object | Convention for new objects | Example |
|---|---|---|
| Tables | snake_case, plural | `portfolio_images` |
| Columns | as EF maps them (PascalCase properties) | `CreatedAt` |
| Indexes | `ix_table_columns` | `ix_artists_user_id` |
| FK constraints | `fk_table_reference` | `fk_subscriptions_plans` |

**Inherited inconsistency, recorded rather than fixed:** the template named some tables in snake_case (`artists`,
`notification_logs`, `plans`, `promo_codes`) and left others at EF's default PascalCase (`PortfolioImages`,
`Reviews`, `ConductReports`, `FeedbackReports`, `AuditLogEntries`); the baseline keeps both. Use snake_case for a
new table, and rename an old one only in a change of its own.

---

## Migrations

History starts at `20261126003949_InitialBaseline` (the schema) and `20261126004023_HangfireSchema` (Hangfire's
tables, created by migration because Hangfire's own installer is turned off). The template's 111 migrations were
deleted, not squashed (extraction 2.1 item 8). The integration fixture applies them with `MigrateAsync()`, and
`MigrationDiscoveryTests` pins that the model has no change the migrations miss.

Always name migrations descriptively.

```bash
# Add migration
dotnet ef migrations add AddPortfolioImageStyle \
  --project SynthCrate.Infrastructure \
  --startup-project SynthCrate.API

# Apply
dotnet ef database update \
  --project SynthCrate.Infrastructure \
  --startup-project SynthCrate.API
```

**Zero-downtime migration order for breaking changes:**
1. Add new nullable column → migrate
2. Deploy code writing to both columns
3. Backfill data
4. Deploy code reading from new column
5. Make column non-nullable → migrate
6. Remove old column in a later release

---

## Soft Deletes

Rows with `DeletedAt` are soft-deleted rather than removed. What deleting an **account** does is a product rule,
not a schema one: a user can delete their account, but never the work others can see (Phi, 2026-11-25; built by
the risk-areas run). Retention and erasure periods are Legal's (L1, L10).

---

## Redis

Redis backs SignalR's backplane, the distributed cache and the fixed-window rate limiter. Key prefixes in use:
`pok:token:{studioId}` and `pok:token-lock:{studioId}` (dormant Payments), plus the rate limiter's own keys. The
template's slot-lock keys went with booking.
