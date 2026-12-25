# Database Instructions — MySQL 8.4 + EF Core

> Load this file when working on entities, migrations, DbContext,
> or anything in `SynthCrate.Infrastructure/Persistence/`.

Rewritten in the extraction (2026-11-26). The template's version described a multi-tenant tattoo-studio schema
(tenant filters on every studio-owned row, appointments, clients, designs, deposits, per-studio currency); none of
that exists here. SynthCrate has **one global catalog**: no row is scoped to a tenant, and who may act on a row is
decided by `OwnershipGuard` (backend.md, "Ownership").

**Stack (2026-11-30, PD7):** EF Core 10 (`10.0.*`; LTS, supported to November 2028) with the MySQL provider
**`Microting.EntityFrameworkCore.MySql` 10.0.14**, the maintained fork of Pomelo (same API; Pomelo 9.0.0 has no EF Core 10
build). It needs MySqlConnector ≥ 2.6.2 and EF Core Relational 10.0.14–10.0.x. The server version is declared once in
`Persistence/DatabaseServerVersion.cs` (MySQL 8.4). Never take Microting or EF Core 11.x while the app is on .NET 10
(Dependabot ignores their majors). Query filters: EF Core 10 reads them with `GetDeclaredQueryFilters()`
(`GetQueryFilter()` is obsolete).

---

## DbContext

`AppDbContext` (Identity + the app's entities) takes only its options; it has no tenant or user dependency, so a
query means the same thing whoever runs it.

| Group | Entities |
|---|---|
| Catalog and people | `Artist` (the creator's profile, `UserId` is its owner), `SocialAccountLink` (artist subject only). (`PortfolioImage`, `Review` and `SavedPortfolioImage` were dropped with the template portfolio, UX5, 2026-11-28, migration `RemoveTemplatePortfolioAndReviews`.) |
| Trust and support | `ContentReport` and the moderation tables (risk-areas P5; `ContentReport` was the template's `ConductReport`), `FeedbackReport` + `FeedbackMessage` (bug reports, ideas, support threads), `AuditLogEntry` |
| Product plumbing | `NotificationLog`, `HelpSearchLog`, `UserOnboardingState`, `TrafficEvent`, `TrafficDailyAggregate`, `Plan`, `PlanPrice` |
| Dormant, studio-keyed (architecture.md, "Feature switches") | `Studio`, `Subscription`, `SubscriptionInvoicePayment`, `SubscriptionRefund`, `SubscriptionRevenueEvent`, `PromoCode`, `ReferralCode`, `ReferralRedemption`, `StudioCredentialRef` |
| Infrastructure | `ExchangeRate` (dormant Payments' lek display), `DataProtectionKey` |

`Studio` has no endpoints. It stays because the dormant modules key on it (extraction 2.1 item 7).

## Query filters: soft delete only

Seven entities carry a global filter, and each filter is **only** `DeletedAt == null`: `Artist`, `NotificationLog`,
`HelpSearchLog`, `PromoCode`, `StudioCredentialRef`, and since the risk-areas run's P1 the catalog's `Release` and
`Track` (the eighth, `PortfolioImage`, went with the template portfolio, UX5, 2026-11-28). Public catalog visibility is one rule, `Application/Catalog/CatalogVisibility` (status,
suspension, soft delete); no public query writes its own. The template's tenant half of every filter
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

- **`data_protection_keys`** (entity `DataProtectionKey`) — global: ASP.NET Core's key ring, shared by every API replica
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
        builder.HasIndex(a => a.Slug).IsUnique().HasDatabaseName(ArtistSlugHelper.SlugIndexName); // ix_artists_slug
    }
}
```

Every foreign key has an index (the fresh baseline was checked for it). **`ix_artists_slug` is unique** (pre-run
cleanup P2, 2026-11-27) and not filtered: a soft-deleted profile keeps its slug reserved. Both code checks
(`ArtistSlugHelper`, `UpdateArtistCommand`) count soft-deleted profiles too (through an approved `IgnoreQueryFilters()`),
and both writers turn a duplicate key on that index (`DuplicateKeyViolation.IsOn`) into the same "slug already in use"
error (422) as the check, so a lost race is never a 500. `Artist.Slug` is nullable; MySQL treats NULLs as distinct.

---

## Naming Conventions (MySQL)

| Object | Convention for new objects | Example |
|---|---|---|
| Tables | snake_case, plural | `portfolio_images` |
| Columns | as EF maps them (PascalCase properties) | `CreatedAt` |
| Indexes | `ix_table_columns` | `ix_artists_user_id` |
| FK constraints | `fk_table_reference` | `fk_subscriptions_plans` |

**Table names are snake_case everywhere** (Phi, 2026-11-27; applied by the pre-run cleanup P3). You don't have to
write it: `TableNaming.ApplySnakeCase` runs last in `AppDbContext.OnModelCreating` and converts every mapped table name
(insert `_` at each lowercase-or-digit to uppercase boundary, then lowercase; idempotent). ASP.NET Identity and the
data-protection key ring have an explicit map instead of the naive `asp_net_*`: `users`, `roles`, `user_roles`,
`user_claims`, `user_logins`, `user_tokens`, `role_claims`, `data_protection_keys`. **Excluded:** Hangfire's
`hangfire_*` tables (created by the library's own script in the `HangfireSchema` migration, kept byte-identical) and
`__EFMigrationsHistory`. **Column names are out of scope** (not decided): they stay as EF maps the properties.
`TableNamingIntegrationTests` pins all of this against the model and the migrated database.

Local MySQL on Windows runs with `lower_case_table_names=1` and stores every table name lowercased; Linux MySQL (such as
the docker-compose `mysql:8.4` image) keeps the case as created by default. With snake_case names the two agree.

---

## Migrations

History starts at `20261127170553_InitialBaseline` (the schema) and `20261127170616_HangfireSchema` (Hangfire's
tables, created by migration because Hangfire's own installer is turned off). The template's 111 migrations were
deleted, not squashed (extraction 2.1 item 8); the baseline was regenerated once more on 2026-11-27 for snake_case
table names and the unique artist slug (pre-run cleanup P3), with `HangfireSchema`'s SQL carried over verbatim. **A
database built from an older baseline cannot be migrated forward: drop and recreate it.** The integration fixture applies them with `MigrateAsync()`, and
`MigrationDiscoveryTests` pins that the model has no change the migrations miss.

Always name migrations descriptively.

```bash
# Add migration
dotnet ef migrations add AddTrackBpm \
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

## Provenance tables (provenance v2, D31)

`track_provenances` (1:1 with `tracks`, key `TrackId`) and `track_provenance_history` (append-only, one row per save)
hold what a creator declares about how a track was made. Migration `AddProvenanceParts` (2026-12-03) added the same
columns to both:

| Columns | Type | Values |
|---|---|---|
| `CompositionOrigin`, `LyricsOrigin`, `VocalsOrigin`, `InstrumentationOrigin`, `PostProductionOrigin` | `varchar(20)`, not null | `PartOrigin` as a string: `AiGenerated`, `AiAssisted`, `Human`, `NotApplicable` |
| `CompositionToolName` … `PostProductionToolName` | `varchar(100)`, null | a tool other than the main generator, AI origins only |
| `GeneratorPlan` | `varchar(64)`, null | the plan the creator had (AS3); "unknown" is accepted |
| `DownloadChannel` | `varchar(20)`, null | `GeneratorWebsite`, `GeneratorApp`, `GeneratorApi`, `ThirdPartyTool`, `Other` (AS3) |

Explicit columns, not JSON, so filters can query them later (PV1). Plan and channel are null on rows declared before
D31 and required on every save from then on. `VocalsMode` and `HumanEditing` (flags int: Edited = 1, Arranged = 2)
stay, but `TrackProvenance.Declare` derives them from the parts (PV3). `AiClassification` (`FullyAi` / `AiAssisted`,
on `track_provenances` only) is set by every declaration (AS1, PV4).

**Backfill (PV6, in the migration's SQL, both tables):** Composition = Arranged ? `AiAssisted` : `AiGenerated`;
Instrumentation = `AiGenerated`; Vocals from `VocalsMode` (Instrumental → `NotApplicable`, SyntheticVocals →
`AiGenerated`, HumanVocals → `Human`, MixedVocals → `AiAssisted`); Lyrics = Instrumental ? `NotApplicable` :
`AiGenerated`; PostProduction = Edited ? `Human` : `AiGenerated`; tool names, plan and channel null; `AiClassification`
computed by the AS1 rule on `track_provenances`. Deriving the v1 fields back from the parts gives the original values.
The new non-null columns are added with an empty default and filled by the backfill in the same migration: there is
no real catalog data (PD2), so the expand-and-backfill steps above weren't needed. `ProvenancePartsMigrationTests`
migrates a database to the migration before, inserts every v1 combination, migrates forward and checks each row.

---

## Soft Deletes

Rows with `DeletedAt` are soft-deleted rather than removed. What deleting an **account** does is a product rule,
not a schema one: a user can delete their account, but never the work others can see (Phi, 2026-11-25; built by
the risk-areas run). Retention and erasure periods are Legal's (L1, L10).

---

## Redis

Redis backs SignalR's backplane, the distributed cache and the fixed-window rate limiter. Key prefixes in use:
`pok:token:{studioId}` and `pok:token-lock:{studioId}` (dormant Payments), plus the rate limiter's own keys. The
template's slot-lock keys went with booking. D68 adds the marks of ended sessions and the sign-in counters
(`backend.md`, "Sessions"); their keys hold ids and hashes only.

---

## Sessions (D68, 2026-12-25)

`user_sessions`, one row per sign-in: `Id`, `UserId`, `TokenHash` and `PreviousTokenHash` (SHA-256, hex, 64), `RotatedAt`,
`CreatedAt`, `LastUsedAt`, `ExpiresAt`, `EndedAt`, `EndReason` (enum as a string, 30), `DeviceLabel` (100, "Firefox on
Windows"). Index `(UserId, EndedAt)`. No query filter, and no foreign key on `UserId` (as `UserOnboardingState`):
account deletion removes the rows by hand. No column holds a usable token, an IP address or a raw user agent.

Migration `20261225001758_AddUserSessions` creates the table and deletes the refresh tokens the Identity user-token table
held (`LoginProvider` `App`), so everybody signs in once more. `Down` drops the table; the old tokens don't come back.

---

## Genres (D50, 2026-12-07)

`genres`: `Id`, `Name` (100), `Slug` (unique), `ParentGenreId` (null for a family; FK to `genres`), `IsActive`
(default true). Index `ix_genres_is_active_name` on `(IsActive, Name)`. No soft delete and no delete endpoint: a genre
is switched off, never removed (GS2).

`tracks.GenreId` is the family (required to publish, optional in the table: tracks published before D50 may have
none). `tracks.SubGenreId` is optional, FK `FK_tracks_genres_SubGenreId` with `ON DELETE RESTRICT`, index
`ix_tracks_sub_genre_id`. That the sub-genre belongs to the genre is a handler rule (`TrackGenreRules`), not a
database constraint.

Seed: the migration `20261207034736_AddGenreIsActiveSubGenreAndSeed` inserts the approved list (PD108): 15 families
and 37 sub-genres with fixed ids, defined in `GenreSeed` (`Persistence/Configurations/GenreConfiguration.cs`) and
applied with `HasData`. Adding a genre later is an admin action, not a
migration; add to `GenreSeed` only when every environment must have the row.

The migration is additive (two columns, two indexes, one foreign key, 52 rows). `Down` removes them; it would fail if a
track still pointed at a seeded sub-genre, which is the point of `RESTRICT`.

---

## Track previews (D60, 2026-12-17)

Migration `20261217145759_AddTrackPreview` adds five nullable columns to `tracks`: `PreviewObjectKey` (varchar 256,
server-built `audio/preview/{trackId}/{uuid}.m4a`, never user input), `PreviewStartMs`, `PreviewDurationMs`,
`PreviewBitrateKbps` (int) and `PreviewReadyAt` (datetime(6)), set together with the existing `PreviewBytes` by
`Track.AttachPreview` and cleared by `DropPreview` and `PurgeStorage`. Nullable and appended, so MySQL 8 adds them
instantly with no rebuild, no default and no backfill; existing tracks have no preview until one is rendered (a
restore, or a new upload). No index: rows are read by id or slug.
