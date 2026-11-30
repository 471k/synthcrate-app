# Architecture — Patterns & Decisions

> Load this file when making structural decisions, adding new features,
> or unsure which layer owns a responsibility.

**Provenance.** SynthCrate's code was extracted (2026-11-24 to 2026-11-26) from a tattoo-studio booking SaaS,
seeded from its commit `e98f433ce7e8db95f493da35250721ae4960b0a8`. That template's `architecture.md` was 8,079
lines of its own history: QA passes, delivery slices, payment flows and decisions about studios, bookings and
deposits. None of it describes this code, so this file was rewritten for what exists; the old text stays readable
in the seed commit (`git show c2508a9:docs/claude/architecture.md`). How the extraction went, phase by phase, is in
`docs/claude/run-report-extraction-2026-11-24.md`.

---

## Layer Responsibilities

```
Domain          Pure business logic. No EF, no HTTP, no DI.
                Entities, value objects, domain exceptions, interfaces.

Application     Orchestration. MediatR handlers, DTOs, validators, ownership guards.
                Depends on Domain + Infrastructure interfaces only.
                No direct EF Core or HTTP here.

Infrastructure  Implementation details. EF Core, Identity, R2 storage, Resend, Twilio, Redis,
                SignalR hubs, Hangfire jobs, POK/Stripe plumbing (dormant).
                Implements interfaces defined in Domain.

API             Entry point. Minimal API endpoints, middleware, auth config, feature switches.
                Calls Application via MediatR only. No business logic here.

Contracts       Request/response DTOs shared between API and (optionally)
                frontend code generation.
```

**Dependency rule:** outer layers depend on inner layers. Never the reverse.
`API → Application → Domain`. Infrastructure implements Domain interfaces.

---

## Adding a New Feature — Checklist

```
Domain
  [ ] Entity in Domain/Entities/ (derive from AuditedEntity if it needs Id/CreatedAt/UpdatedAt/DeletedAt)
  [ ] Status enum in Domain/Enums/ if applicable
  [ ] Interface in Domain/Interfaces/ if infra needed

Application
  [ ] Command + Handler for each write operation; OwnershipGuard on every owned write
  [ ] Query + Handler for each read operation; OwnershipGuard on every non-public read
  [ ] FluentValidation validator per command
  [ ] Request/Response DTOs in Contracts/

Infrastructure
  [ ] EF Core configuration in Persistence/Configurations/ (an index on every foreign key)
  [ ] Migration generated and reviewed
  [ ] External service implementation if needed

API
  [ ] Endpoint class in Endpoints/, mapped from Program.cs (or MapDormantModules for a dormant module)
  [ ] Authorization policy on each endpoint; an anonymous one adds a row to "AllowAnonymous Exceptions"

Frontend
  [ ] RTK Query endpoints in the feature's api slice, on the shared baseQuery
  [ ] Components in features/<domain>/components/
  [ ] Route added to the router with the correct role guard (and the feature flag, if dormant)

Tests
  [ ] Unit tests for domain logic
  [ ] Integration test for each command and query handler
  [ ] Ownership test: another user gets 404 on each owned write and non-public read

Cross-cutting (every feature, no exceptions — CLAUDE.md rules 6 and 7)
  [ ] Benchmarked against the current industry standard for every role it touches (CLAUDE.md rule 6 names the
      comparison set: Beatport, Bandcamp, SoundCloud, Traxsource, Juno Download; ElevenMusic, Mureka, Suno/Udio
      community features; B2B SaaS back-office standards for admin). Search the web; don't rely on memory.
  [ ] `frontend/src/features/help/helpContent.ts` updated (or "no Help change" stated)
  [ ] Standalone manual (`frontend/public/user-manual/index.html`) updated to match: one section per article,
      the article id as its anchor (`helpScope.test.ts` fails otherwise)
  [ ] Onboarding tour (`frontend/src/features/help/tours/{listener,creator,labelManager,admin}Tour.ts`) updated if
      the feature touches a nav item, a primary button or an existing `data-tour="..."` target
```

**Trust & safety reference set** (for report and moderation features): Uber, Airbnb, Etsy, Upwork —
category-taxonomy report flows with severity-gated escalation. Carried over from the template, where the vertical
booking comparators documented no such flow; re-check it against the music and AI-music platforms above.

---

## Data isolation: global catalog + ownership guards

```
Request arrives
    ↓
JWT validated (ASP.NET Core Identity); claims: user id, role. No tenant claim.
    ↓
Authorization policy checks the role (ListenerAndAbove, CreatorAndAbove, AdminOnly, ...)
    ↓
Endpoint → MediatR → Handler
    ↓
Handler: public read → the catalog's visibility rule
         owned write / non-public read → OwnershipGuard (404 unless owner or admin)
    ↓
AppDbContext: the only global filters are soft-delete ones (database.md)
    ↓
Response
```

There is one catalog. A policy says which roles may call an endpoint; `OwnershipGuard`
(`Application/Common/Guards/OwnershipGuard.cs`) says which rows a caller may act on. The guard never relies on a
query filter, answers 404 for both a missing row and someone else's, and lets `admin` through. `ICurrentUser` is
the caller; inject it rather than passing a user id through a request. Details: backend.md, "Ownership".

---

## Feature switches (dormant modules)

**Convention:** `Features:<Module>:Enabled` (bool, default `false`), one per dormant module, bound once from
configuration (`FeatureSwitchOptions.From`, section `Features`). There is no switch package.

| Module | When on, maps | When on, registers recurring jobs |
|---|---|---|
| `Billing` | `MapBillingEndpoints` (subscription, checkout, portal, Stripe webhook), `MapPlatformBillingEndpoints` (MRR, revenue retention, subscriptions oversight, failed refunds, plan-usage report) | `past-due-reminder`, `storage-reconciliation` |
| `Payments` | `MapPaymentEndpoints` (POK connect/status, capabilities) | `vault-health-check`, the four `exchange-rate-*` jobs |
| `PromoCodes` | `MapPromoCodeEndpoints` | none |
| `Referrals` | `MapReferralEndpoints`, `MapPlatformReferralEndpoints` | none |

- **Off means absent:** the endpoint groups are not mapped (a request gets 404 from routing) and the module's
  recurring jobs are removed with `RemoveIfExists`, so a module switched off after a deploy that ran it stops
  too. The code still compiles and its unit tests still run.
- Always on, though they sit beside dormant code: **plan management** (`MapPlanEndpoints`, `/api/v1/billing/plans`)
  and the public plans list, and the public exchange-rate and country-currency reads.
- Existing per-module switches (e.g. `Payments:SavedCardsEnabled`) stay as they are, under the module switch.
- `FeatureSwitchMappingTests` proves each group is unmapped when its switch is off. A test that exercises a
  dormant group maps it directly (e.g. `RevenueLedgerEndpointTests` maps `MapPlatformBillingEndpoints`).
- The frontend mirrors the switches at build time (`VITE_FEATURES_<MODULE>`, frontend.md "Feature switches"),
  because no config endpoint exists to read them from. Turn a module on in both places.

---

## Hangfire Job Conventions

Jobs are typed classes. Recurring jobs are registered in `Program.cs` (one-time setup run only); the dormant
modules' jobs go through `RegisterDormantJobs`.

| Job | Schedule (UTC unless noted) | Module |
|---|---|---|
| `TrafficRollupJob` | daily 02:30 | always on |
| `OrphanedObjectSweepJob` | daily 05:30 (report-only unless `OrphanedObjectSweep:Mode=Quarantine`) | always on |
| `R2ExportJob` | daily 06:00 | always on |
| `AiDetectionDispatchJob` | every minute (`DisableConcurrentExecution`) | always on, gated by `AiDetection:Enabled`; waits as "not configured" without a key or R2 |
| `AiDetectionRescanSweepJob` | daily 03:45 | always on, gated by `AiDetection:Enabled` |
| `PastDueReminderJob`, `StorageReconciliationJob` | daily 07:00, 08:00 | Billing |
| `VaultHealthCheckJob` | every 5 min | Payments |
| `ExchangeRateFetchJob` (×4) | weekdays 12:40, 14:00, 17:00 + stale check 09:00, Europe/Tirane | Payments |
| `TrialExpiryJob`, `TrialExpiryWarningJob`, `GracePeriodEndJob` | scheduled per subscription | Billing |

### Jobs: one line per run

Every job, recurring or scheduled per entity, writes **exactly one Information line per run that says
what it examined and what it did, zero and "skipped" included**. Without it, an idle run and a run that
never happened look the same.

- **Sweeps** (recurring): `"{Job} checked {N} ...: {M} changed, {F} failed"`, logged
  after the work. An early return for "nothing to do" logs its own zero line first.
- **Per-entity jobs** (`Schedule`/`Enqueue` in `JobScheduler`): `"{Job} {EntityId}: {Outcome}"`. When
  there are several early returns, put the work in a private method that returns the outcome string,
  and let the public method log it once (`TrialExpiryJob` shows the shape).
- **Failures throw.** `HangfireJobOutcomeLogFilter` logs `HangfireJobFailed`, which the alert in
  `docs/infra/alerting-runbook.md` matches. Only a failure the job swallows on purpose needs its own
  Warning or Error line.
- **Ids only, never PII** (CLAUDE.md rule 3). When the outcome is per-recipient or per-channel, the line
  carries the entity id and the outcome lives in rows (e.g. `NotificationLog`).
- **The filter also logs `HangfireJobSucceeded {Type}.{Method} {DurationMs}` for every job**, so
  "did it run?" is one log query without any per-job code.
- **What this does not answer:** whether a job scheduled once ran *when it should have*. A lost scheduled job
  leaves no line at all. That needs reconciliation, which is not built.

---

## SignalR

| Hub | Path | Groups | Events (server → client) |
|---|---|---|---|
| `NotificationHub` | `/hubs/notification` | `user:{userId}` on connect; admins also `platform:admin-notifications` | `NotificationReceived`; risk-areas P5, to `user:{id}` with ids only (`IRealtimeNotifier.NotifyUserAsync`): `ModerationDecisionIssued` (the creator), `ModerationAppealDecided` (the appellant), `ReportResolved` (a signed-in reporter) |
| `SupportHub` | `/hubs/support` | `ticket:{feedbackReportId}`, joined only by the submitter or an admin (`FeedbackReport.IsAccessibleBy`) | `SupportMessageReceived` |
| `TrafficHub` | `/hubs/traffic` | admins | `TrafficSnapshotUpdated` (every 5 s while an admin is connected) |
| `ScheduleHub` | `/hubs/schedule` | `user:{userId}` on connect | none (kept as the default user channel; the risk-areas run sets new events) |

Always push from Application or Infrastructure (handlers, jobs) through `IRealtimeNotifier`. Never push directly
from an endpoint handler. `IRealtimeNotifier.NotifyStudioAsync` is dormant: no client joins a studio group.

---

## Feature Module Map

What exists after the extraction. "Owner" is the column the ownership rule compares against.

| Module | Backend | Frontend | Owner / visibility | Notes |
|---|---|---|---|---|
| Auth and account | `AuthEndpoints`, `Application/Auth` | `features/auth` | the caller | Sign-in, listener sign-up (`/register`), **creator sign-up** (`/register/creator`, creates the user and their `Artist`), Google/Apple OAuth (listener accounts), refresh, password reset, email verification and change. No tenant claim |
| Creator profile | `ArtistEndpoints`, `Application/Artists` | `features/artists` (Profile and Social tabs; nav "My profile") | `Artist.UserId` | Profile (name, email, public slug), photo, bio. One profile per user (unique index). The template portfolio, its reviews and saved images were deleted (UX5, 2026-11-28; migration `RemoveTemplatePortfolioAndReviews`) |
| Social verification | `SocialEndpoints`, `Application/Social` | `features/social` | the artist's owner | Artist subject only. TikTok, Facebook, X, YouTube by OAuth or a `SYNTH-` bio code; `SocialPlatform.Instagram` remains as a value with no provider |
| Public catalog | `PublicEndpoints` (`/api/v1/public/plans`, visitor geo, currency, lek rate, traffic beacon), `Application/Public` | `features/public` (`PublicCatalogLayout`: the shell of `/` signed out, `/charts/*`, `/genre/*`, `/track/*`, `/release/*`, `/artist/*`, `/discover`; `HomePage` at `/`, UX2; `PublicCreatorPage` at `/artist/:slug`, UX3; `DiscoverPage` at `/discover`, the music browse page, UX4; the After Hours palette comes from `AppThemeScope` in `main.tsx`, UX7) | public | The creator page, the browse list and the catalog reads live in SEO and Catalog (`/api/v1/creators/{slug}`, `/api/v1/tracks`, `/api/v1/genres`). The old creator read, the portfolio feed, review reads and the artist view counter were deleted with the template portfolio (UX5, 2026-11-28) UX9 (2026-11-28): the tattoo-era `/features` and `/faq` pages were deleted (SPA redirect home, nginx 301); `/pricing` and `/refund-policy` are routed, prerendered and linked only while `FEATURES.billing` is on; the sitemap's pages shard is `/`, `/discover`, `/contact` |
| Audio cost (risk-areas P7) | `AudioCostEndpoints` (`/api/v1/platform/audio-cost/estimate`, `/metering`, `/status`, AdminOnly, read-only); `Application/AudioCost/AudioCostModel` (`AudioCostEstimator`, queries, `AudioCostStatusStore`); `Infrastructure/Jobs/AudioCostBudgetJob` (+ `AudioCostMetrics`, gauge `synthcrate_audio_cost_estimate_usd`, registered additively in `Program.cs`) | `features/platform` (`AudioCostPage` at `/platform/audio-cost`, `AudioCostBanner` in the admin layout) | admin only | Estimates only (Finance decides, F6); rates are configuration (`AudioCost:Rates`, R2 verified 2026-11-24); no budget by default; never pauses anything; see docs/specs/audio-cost-model.md |
| SEO (risk-areas P6) | `SeoEndpoints` (`/api/v1/public/seo/{type}/{slug}` payload, `/seo-shell/{type}/{slug}` crawler HTML, `/embed/{type}/{slug}`, `/api/v1/releases/{slug}`, `/api/v1/genres/{slug}`, `/api/v1/genres` (UX2 home page genre list), `/api/v1/creators/{slug}` (UX3 creator page), `/sitemap.xml`, `/sitemaps/{type}-{n}.xml`, `/robots.txt`); `Application/Seo` (`SlugGenerator`, `SeoPayloadBuilder`, `JsonLd`, `SeoRendering`: shell, embed, `SitemapShards`; `SeoQueries`, `SitemapBuilder`); `Infrastructure/Jobs/SitemapRegenerationJob`; `SlugRedirect` | `features/seo` (`SeoHead` on every public catalog page), `features/tracks` (`PublicReleasePage` at `/release/:slug`, `GenrePage` at `/genre/:slug`) | public reads through the visibility rule | One payload feeds the SPA head and the crawler shell (equivalence by construction); JSON-LD safely escaped; thin-page guard (`Seo:MinVisibleItemsToIndex` 3); shards ≤ 45,000 URLs or 45 MiB; D11b 410/404; nginx dynamic rendering is the interim (F11); see docs/claude/seo.md |
| Files | `FileEndpoints`, `Application/Files` | `usePresignedUpload` | `{userId}/…` key prefix | Presigned R2 uploads; a caller may reference only their own prefix |
| Notifications | `NotificationEndpoints`, `Application/Notifications`, `NotificationHub` | `features/notifications` | recipient | Admins see platform notices; creators their own; other callers see none |
| Feedback and support | `FeedbackEndpoints`, `Application/Feedback`, `SupportHub` | `features/feedback` | `FeedbackReport.SubmitterUserId` | Bug reports, feature requests, general feedback, support threads. Admin inbox with an internal note never returned to the submitter |
| Moderation (risk-areas P5; adapted in place from the template's conduct reports) | `ModerationEndpoints` (`POST /api/v1/reports` anonymous; `/api/v1/creator/moderation` notices and appeals; admin `/api/v1/platform/moderation/*` reports, notes, assignment, decisions, flags, appeals, protected names; `/platform/creators/{id}/moderation`, `/suspend`, `/unsuspend`), `Application/Moderation` (`ModerationCommands`, `ModerationQueries`, `ModerationTargets`, `ModerationServices`: statement of reasons, propagation, notifier, signals, protected-name screen), `Application/Catalog/CatalogCache` | `features/moderation` (`ReportDialog` on public track pages, `ModerationQueuePage` at `/platform/moderation`, `ModerationNoticesPage` at `/creator/moderation`, `CreatorSuspensionPanel` on `/platform/creators/:artistId/uploads`) | reports and decisions admin-only; a creator reads and appeals only decisions on content they owned (`CreatorArtistId`, else 404) | `ContentReport` (table renamed from `conduct_reports`), `ModerationDecision` (frozen statement-of-reasons JSON, `PreviousStatus`), `ModerationAppeal` (one per decision), `ModerationNote`, `ProtectedName`, `ModerationFlag`; D11b: taken down → 410, other hidden → 404; thresholds unset (F14), no auto-suspension; policy text placeholders (F2) |
| Help and onboarding | `HelpEndpoints`, `Application/Help`, `Application/Onboarding` | `features/help` | the caller | Search log, tour status. Help content and tours are frontend |
| Platform (admin) | `PlatformEndpoints` (`MapPlatformEndpoints`), `TrafficHub` | `features/platform` | admin | Overview, platform stats, Help insights, audit log (filter by target), live traffic and history |
| Plans | `BillingEndpoints.MapPlanEndpoints`, `Application/Plans` | `PlanManagementPage` | admin | Always on. One seeded core tier, **Free** |
| Billing (dormant) | `BillingEndpoints`, `MapPlatformBillingEndpoints`, `Application/Billing` | `features/billing`, admin subscription pages, and the public `PricingPage`/`RefundPolicyPage` (UX9) | studio | Stripe subscriptions, revenue ledger, dunning. Behind `Features:Billing` (frontend: `FEATURES.billing`, which also routes `/pricing` and `/refund-policy`) |
| Payments (dormant) | `PaymentEndpoints`, `Application/Payments` | none | studio | POK provider plumbing only (connect, status, capabilities, Vault credentials). Behind `Features:Payments` |
| Promo codes (dormant) | `PromoCodeEndpoints`, `Application/PromoCodes` | `features/promo-codes` | studio | Behind `Features:PromoCodes` |
| Referrals (dormant) | `ReferralEndpoints`, `MapPlatformReferralEndpoints`, `Application/Referrals` | admin referral page | studio | Redemption went with studio registration. Behind `Features:Referrals` |
| Studio (entity only) | `Studio`, `Application/Studios` (`StudioCurrencyLock`, always false) | none | — | No endpoints; kept because the dormant modules key on it |
| Plays and charts (risk-areas P4) | `PlayEndpoints` (`/api/v1/plays/start`, `/complete`, `/api/v1/charts/{type}`, `/api/v1/creator/tracks/{id}/stats`, admin `/platform/tracks/{id}/play-exclusions`, `/platform/staff-picks`); `Application/Plays` (`PlayCommands`, `PlayCrypto`, `PlayProcessing`: sweep, aggregation, retention; `PlayQueries`); `Application/Charts` (`ChartComputer`, `ChartQueries`); `Infrastructure/Jobs/PlayJobs` (`PlayFraudSweepJob`, `PlayAggregationJob`, `PlayEventRetentionPurgeJob`, `ChartComputeJob`, `ChartSnapshotRebuildJob`); `HttpPlayClientContext`, `RedisPlayTokenReplayStore` | `features/plays` (`TrackStatsPanel` on `/creator/tracks/:id`, public `/charts/:type`, admin `/platform/charts` staff picks and play inspector) | `CatalogOwnershipGuard` on creator stats; admin-only inspector and staff picks (audited) | `PlayEvent` (hashed identifiers only, one reason code per exclusion), daily aggregates, versioned `ChartSnapshot`s; D11a stateless signed tokens; off by default until the staging load test (`load-tests/play-ingestion.js`); thresholds are placeholders (F7, F8); retention unset (F1) |
| Uploads (risk-areas P3) | `CreatorCatalogEndpoints` (`/tracks/{id}/original-upload`, `/complete`, `/upload-quota`; rate limits `upload-presign`, `upload-complete`, `track-create` per user), admin `/platform/creators/{id}/upload-quota`, `/upload-tier`, `/upload-limit-override`; `Application/Uploads`; `Infrastructure/Jobs/HashOriginalJob`, `IncomingAudioCleanupJob`; storage: `IAudioStorage` (`Domain/Interfaces`), `R2AudioStorage`, `AudioStorageRegistration`, `PublicBucketAudioGuard` (PD4, private audio bucket) | `features/tracks` (`TrackAudioUpload`, `UploadQuotaSummary`, `CreatorQuotaAdminPage` at `/platform/creators/:artistId/uploads`) | `CatalogOwnershipGuard` on every upload route; admin-only tier and overrides | Staging → sniff → copy (D11c): keys built from ids only (`audio/incoming/{trackId}/{uuid}` → `audio/original/{trackId}/{uuid}.{ext}`); size from HEAD; SHA-256 identical-file rules; creator-keyed limits on `IPlanLimitService` (free plan × trust tier, admin override; placeholders F5); `IAudioInspector` not configured (F12) |
| Catalog (risk-areas P1, P2) | `CreatorCatalogEndpoints` (`/api/v1/creator/releases`, `/tracks`, `/tracks/{id}/provenance`, `/publish`), `CatalogEndpoints` (`/api/v1/ai-generators`, `/api/v1/tracks/{slug}`, `/api/v1/tracks` (UX2 newest tracks; UX4 browse filters and paging), admin `/platform/ai-generators`, `/platform/attestation-wordings`), `Application/Catalog` (`CatalogVisibility`, `CatalogSlugs`, commands), `Application/Tracks` (provenance), `Application/Charts/ChartEligibility`, `Common/Guards/CatalogOwnershipGuard` | `features/tracks` (`/creator/tracks`, `/creator/tracks/:id`, public `/track/:slug`, admin `/platform/ai-provenance`) | `Release`/`Track` → `Artist.UserId`; public reads through `CatalogVisibility` | `Release` (Draft/Published/Hidden/TakenDown) and `Track` (Uploaded→Processing→Processed→Published, Failed, Hidden, TakenDown) with restorable status; `Genre`; `ModerationFlag` (queue in P5). A suspended creator cannot write or upload (403). `IAudioProcessingGateway` seam (dev gateway only in Development/Testing) |
| AI detection (2026-11-28) | `CatalogEndpoints` (`GET /api/v1/tracks/{slug}` gains `aiDetection`), `CreatorCatalogEndpoints` (`GET /api/v1/creator/tracks/{id}/ai-detection`, `POST …/ai-detection/review-request`), `AiDetectionEndpoints` (AdminOnly: `/api/v1/platform/ai-detection/status`, `/scans`, `/scans/{id}`, `/platform/tracks/{id}/ai-detection/rescan`, `/visibility`); `Application/AiDetection` (`AiDetectionOptions`, `AiScanRequester`, `IAiDetectionQuota`, `AiScanFlagRules`, `AiDetectionText`, queries and commands); `Domain/AiDetection/TrackAiScan`; `Infrastructure/Services/AiDetection` (`ShLabsAiMusicDetector`, `NotConfiguredAiMusicDetector`, `FakeAiMusicDetector` Testing only, `RedisAiDetectionQuota`, `AiDetectionReadiness`); `Infrastructure/Jobs/AiDetectionJobs` (`AiDetectionDispatchJob`, `AiDetectionRescanSweepJob`); `HashOriginalJob` requests the upload scan | `features/tracks` (`AiDetectionPanel` on `/track/:slug`, `CreatorAiDetectionPanel` on `/creator/tracks/:id`, `AiDetectionAdminPage` at `/platform/ai-detection`), `features/moderation` (`FLAG_TYPE_LABELS`, "Open AI scan" on Track flags) | public score on the public track read (visibility rule unchanged); creator routes through `CatalogOwnershipGuard` (404 for others) + `EnsureNotSuspended` on the review request; admin routes AdminOnly, rescan and visibility audited | `track_ai_scans` append-only history; `Track.AiScoreHiddenReason`; flags `AiScanScoresHuman`, `AiVocalsDeclarationMismatch`, `AiScanReviewRequested`; AD1–AD8 below; thresholds placeholders (O4), limits SH Labs free plan (O1); Legal review of vendor terms is a launch blocker (AD7) |
| Account deletion (risk-areas P1.7) | `AccountEndpoints` (`POST /api/v1/account/delete`), `Application/Account` | `features/account` (`/account/delete`) | the caller | Re-confirms the password; deletes private rows and the Identity user; a creator profile is detached (`UserId` null, `AccountDeletedAt`) and its published work stays public |

---

## IgnoreQueryFilters() Approved Usages

The only global filters are the seven soft-delete ones (database.md). So an `IgnoreQueryFilters()` call means "this
read also sees soft-deleted rows" on `Artist`, `NotificationLog`, `HelpSearchLog`, `PromoCode`, `StudioCredentialRef`,
`Release` and `Track`, and **does nothing** on any other entity. (`PortfolioImage` and its filter went with the template
portfolio, UX5, 2026-11-28.) Every call in retained code was kept as it was
(extraction 2.1 item 6); the 11 removed during tenancy went with the studio queries they belonged to.

**Counts (production projects, code only, comments excluded):** 230 at the seed → 77 after deleting the tattoo
domain → 54 after deleting the studio features → 43 before UX5 → **34 now** (UX5 removed the nine effective calls in
the deleted portfolio, review and saved-image code, 2026-11-28): **11 effective**, **23 no-ops** on unfiltered
entities. "Template #" is the number the template's table gave the row; code comments that say
"usage #N — see architecture.md" refer to it.

**Effective (the entity has a soft-delete filter):**

| Location | Entity | Why it sees soft-deleted rows | Template # |
|---|---|---|---|
| `Application/Artists/ArtistSlugHelper.cs` | Artist | A slug must be unique across all profiles, soft-deleted ones included: their slugs stay reserved (2026-11-27; until then it restated `DeletedAt == null`) | — |
| `Application/Artists/Commands/UpdateArtistCommand.cs` | Artist | Same uniqueness check, soft-deleted profiles included, when a creator changes their slug | — |
| `Application/Social/Commands/ExchangeSocialOAuthCodeCommand.cs` | Artist | Anonymous OAuth callback; the `state` parameter is what is trusted; inactive artists refused | — |
| `Infrastructure/Services/StoredObjectReferenceReader.cs` (×2) | Artist, Track | The orphan sweep must count every stored reference, deleted rows included, before it treats an object as unreferenced | — |
| `Application/Notifications/Queries/GetNotificationsQuery.cs` | NotificationLog | Admin platform notices; `DeletedAt == null` restated | — |
| `Application/Platform/Queries/GetPlanUsageReportQuery.cs` (notifications) | NotificationLog | Admin report, dormant counting (same as `PlanLimitService`) | 25 |
| `Infrastructure/Services/PlanLimitService.cs` | NotificationLog | Dormant plan-limit counting | — |
| `Infrastructure/Services/PlanLimitService.cs` (creator limits) | Artist | A soft-deleted creator's trust tier is still read for their limits (risk-areas P3.3) | — |
| `Application/Platform/Queries/GetHelpSearchInsightsQuery.cs` | HelpSearchLog | Admin aggregate of Help searches | 39 |
| `Infrastructure/Services/Pok/PokAuthClient.cs` (credential) | StudioCredentialRef | Dormant POK credential lookup; `DeletedAt == null` restated | — |
| `Application/Catalog/CatalogSlugs.cs` (×2) | Track, Release | A new slug must not reuse a soft-deleted page's address (risk-areas P1) | — |
| `Application/Account/Commands/DeleteMyAccountCommand.cs` (×3) | HelpSearchLog, NotificationLog, Artist | Account deletion removes the account's soft-deleted private rows too, and detaches a soft-deleted creator profile, so no row keeps pointing at the deleted account (risk-areas P1.7) | — |

**No-ops (the entity has no filter; kept per 2.1 item 6, safe to remove in a later change):**
`Studio` ×12 (`ActivateSubscriptionManuallyCommand`, `AdminGenerateReferralCodeCommand`,
`BackfillSubscriptionBilledAmountsCommand`, `CancelSubscriptionCommand`, `ExtendTrialCommand`,
`GetPlanUsageReportQuery`, `GetPlatformStatsQuery`, `GetPlatformSubscriptionsQuery`, `MrrInputLoader`,
`PokAuthClient`, `ReferralRewardService` ×2); `ReferralCode` ×8 (`AdminGenerateReferralCodeCommand` ×2,
`DeactivateReferralCodeCommand`, `DeleteReferralCodeCommand`, `ReactivateReferralCodeCommand` ×2,
`GetPlatformReferralCodesQuery`, `ReferralRewardService`); `Subscription` ×2 (`SetDunningExclusionCommand`,
`ReferralRewardService`); `ReferralRedemption` ×1 (`ReferralRewardService`). All in dormant modules or admin-only
handlers.

A new call needs an explicit `admin` check or a row here, in the same change (CLAUDE.md rule 1).

---

## AllowAnonymous Exceptions

Every other endpoint carries `.RequireAuthorization("<Policy>")`. A new anonymous endpoint adds a row with its
mitigation in the same change (CLAUDE.md rule 2).

| Endpoint | Why anonymous | Mitigation |
|---|---|---|
| `POST /api/v1/auth/login`, `/register`, `/register/creator`, `/oauth/login`, `/oauth/register`, `/forgot-password`, `/reset-password`, `/refresh` | Sign-in and sign-up happen before a token exists | `auth` rate limit; `/register` and `/oauth/register` accept only the `listener` role (validators); `/register/creator` always creates a `creator` |
| `GET /api/v1/auth/verify-email`, `GET /api/v1/auth/confirm-change-email` | Opened from an emailed link | Signed, expiring Identity tokens (shared Data Protection key ring); `verify-email` rate-limited |
| `POST /api/v1/dev/sign-in` (dev auto sign-in, 2026-11-29) | Local testing: the dev app opens signed in, before any token exists | **Mapped only in the Development environment with `DevAuth:Enabled=true`** (`DevAuthEndpoints.IsAllowed`; any other environment never maps it, whatever the config says, and logs a warning if the switch is set); signs in only as a seeded demo account (`DevAccounts`, by role: listener, creator, admin; validator), which exists only where `Seeding:Enabled` ran, never a real database; ordinary tokens, so RBAC and ownership guards apply; `auth` rate limit |
| `GET /sitemap.xml`, `GET /sitemaps/{type}-{n}.xml`, `GET /robots.txt` (risk-areas P6) | Search engines | `public-read` rate limit; the index lists stored shards; a shard name is validated against `{type}-{n}` before any storage read; shards hold only visible, indexable pages (thin pages left out); robots.txt is generated (sitemap line; /api/, /hubs/, /hangfire disallowed) |
| `GET /api/v1/public/seo/{type}/{slug}`, `/seo-shell/{type}/{slug}` (risk-areas P6) | The SPA head and crawler bots | `public-read` rate limit; built through the visibility rule (404 hidden, 410 taken down, 301 old slug); cached in Redis 10 minutes, keys removed on takedown; the shell is HTML-encoded and sends `X-Frame-Options: DENY` and `frame-ancestors 'none'` |
| `GET /api/v1/public/embed/{type}/{slug}` (risk-areas P6) | Embedded players on other sites | `public-read` rate limit; tracks and releases only; visibility rule; no state, no sign-in; `frame-ancestors *` (the only framable route), noindex |
| `GET /api/v1/releases/{slug}`, `GET /api/v1/genres/{slug}` (risk-areas P6) | Public release and genre pages | `public-read` rate limit; visibility rule on the release and every listed track |
| `GET /api/v1/tracks?page=&pageSize=&genre=&generator=&vocals=` (UX2; filters UX4, 2026-11-28) | The catalog front page's "New tracks" and `/discover`, the music browse page | `public-read` rate limit; `CatalogVisibility.WherePubliclyVisible()` on every row; `pageSize` 1–50 (default 12), `page` ≥ 1, `vocals` a `VocalsMode` name (validator); unknown genre or generator slug 404; genre includes its direct children; not cached, so a takedown shows at once |
| `GET /api/v1/genres` (UX2, 2026-11-28) | The catalog front page's genre list | `public-read` rate limit; only genres with at least `Seo:MinVisibleItemsToIndex` visible tracks (the genre sitemap rule), so the home page never links to a noindex page; names and slugs only; not cached |
| `GET /api/v1/creators/{slug}` (UX3, 2026-11-28) | The public music creator page | `public-read` rate limit; `WherePubliclyVisible()` on the creator, every track and every release (suspended or soft-deleted creator 404, old slug 301 via `SeoPayloadBuilder`); tracks capped at 50; public fields only (no portfolio, rating, review count or own-profile flag); not cached |
| `GET /api/v1/public/plans` | Public plan list (dormant pricing page) | `public-read` rate limit; public fields only. (The old creator read, `/artists/{slug}/reviews`, `/portfolio/feed` and `/portfolio/{imageId}/reviews` were deleted with the template portfolio, UX5, 2026-11-28) |
| `GET /api/v1/public/geo/visitor`, `/countries/{code}/default-currency`, `/exchange-rates/eur-all` | Public helpers (visitor region; dormant money display) | `public-read` rate limit; no personal data returned |
| `POST /api/v1/public/traffic/beacon` | Anonymous visit counting | `public-write` rate limit; the beacon stores no IP in clear. (The artist view counter was deleted with the template portfolio, UX5) |
| `GET /api/v1/social/{platform}/callback` | OAuth provider redirect | `public-write` rate limit; the signed `state` parameter is trusted, not the caller or the route value |
| `POST /api/v1/webhooks/stripe/billing` (Billing, dormant) | Stripe calls it | Mapped only with `Features:Billing:Enabled`; Stripe signature verified |
| `GET /api/v1/ai-generators`, `GET /api/v1/tracks/{slug}` (risk-areas P2) | Public catalog: the generator list creators and listeners see; a public track page with its provenance | `public-read` rate limit; the track read composes `CatalogVisibility.WherePubliclyVisible()` (anything not visible is 404); the generator list returns active names only |
| `GET /api/v1/charts/{type}` (risk-areas P4) | Public charts (top-100, genre-top-100, hype, staff-picks) | `public-read` rate limit; reads stored snapshots only (never computes); `ChartEligibility` (the visibility rule) re-applied on read; `Cache-Control: public, max-age=300` |
| `POST /api/v1/plays/start` (risk-areas P4) | Anonymous play start | `plays` rate limit (per user, else per hashed client address); **no database write**; the track must be publicly visible (else 404); returns an HMAC-SHA256 token (track, issue time, device hash, token id, source) with an expiry; 404 while `Plays:IngestionEnabled` is false (default), 503 while the key or pepper is unset |
| `POST /api/v1/plays/complete` (risk-areas P4) | Anonymous play completion | `plays` rate limit; signature and expiry checked; single use through Redis `SET NX`; server-side timing plausibility; idempotent on `(ClientEventId, TrackId)` (unique index); writes at most one row holding only hashed identifiers; counts are decided later by the sweep |
| `POST /api/v1/reports` (risk-areas P5) | Anonymous content report | `report-create` rate limit (10 per hour per user, else per hashed client address); honeypot field (filled: 202, nothing stored); validators with length caps and an http(s)-only claimed-work URL that is stored, never fetched; the target must be publicly visible (else 404); writes one row (client address only as the truncated, peppered hash) and changes nothing else |

Removed with their features (template rows): studio pages and embed, guest booking, public slots/services/
deposits, shared designs, unsubscribe, Instagram data deletion, the unsigned POK webhook, the external API.

---

## Decisions Log

Newest last. Each entry: the decision, who made it, and why. Template decisions before 2026-11-24 are in the seed
commit; only those still governing retained code are restated here.

| Date | Decision | By | Why / consequence |
|---|---|---|---|
| 2026-11-24 | **Tenancy: global catalog + ownership guards.** No `TenantEntity`, tenant filters, `ICurrentTenant`, `TenantMiddleware` or `tenant_id` claim; `OwnershipGuard` on every owned write and non-public read (404, admin passes, no filter reliance), each with an integration test | Phi | A music catalog is one public space; per-tenant isolation fit a studio SaaS, not this. Prompt 2.1 item 1 |
| 2026-11-24 | Names: `SynthCrate.slnx`, `SynthCrate.{Domain,Application,Infrastructure,API,Contracts}`, tests `SynthCrate.{UnitTests,IntegrationTests}`, `synthcrate-frontend`, images `synthcrate-api`/`synthcrate-frontend`, database `synthcrate` | Phi (prompt 2.1 item 2) | |
| 2026-11-24 | Roles `client → listener`, `artist → creator`, `owner → label_manager`, `admin`; policies `ListenerOnly`, `ListenerAndAbove`, `CreatorAndAbove`, `LabelManagerOnly`, `AdminOnly`. `ExternalApiAccess` was later removed with the external API | Phi (2.1 item 3) | No role string `client`/`artist`/`owner` remains in code |
| 2026-11-24 | CD disabled: `.github/workflows/cd.yml` moved to `docs/infra/cd.yml.inherited` with a header listing what must change before it is restored | Phi (2.1 item 4) | No SynthCrate infrastructure exists yet (E3) |
| 2026-11-24 | Soft delete, interim: each filter lost its tenant half and kept `DeletedAt == null`; every `IgnoreQueryFilters()` call in retained code kept | Phi (2.1 item 6) | Changes no behaviour; the final method is E5 |
| 2026-11-24 | Dormant code keeps its studio keys; `Studio` stays with no endpoints; a dormant entity that derived from `TenantEntity` gets its own `StudioId` | Phi (2.1 item 7) | Monetization rekeys it. The run report lists every `.cs` file with `StudioId` |
| 2026-11-24 | Fresh history and a fresh baseline: the template's 111 migrations deleted; `InitialBaseline` + `HangfireSchema` regenerated after tenancy (2026-11-26) and applied by the integration fixture with `MigrateAsync()` | Phi (2.1 item 8) | Hangfire's schema stays a migration because Hangfire's installer is off |
| 2026-11-25 | **Payments reduced to provider plumbing.** Deposits, cash, splits, refunds, invoices, client tokens and saved cards deleted; `IPaymentProvider`, POK auth/credential/verification, Stripe billing services, `CardCurrencyGuard`, `PokConnectionCheck`, the POK connect/status and capabilities endpoints kept dormant | Phi | Every template payment belonged to an appointment and a client |
| 2026-11-25 | Messaging, GiftCards, SavedPaymentMethods, Waitlists, Campaigns and ClientReferrals deleted, not kept dormant | Claude applying Phi's ruling; **confirmed by Phi, do not restore** | Their whole purpose was tattoo clients or appointments |
| 2026-11-25 | **Studio-centric features deleted**: public studio page, embed, studio reviews, studio conduct inbox, owner studio settings, studio API keys and external API, outbound webhooks, join invites, per-studio notification preferences, studio and solo-artist registration, the studio roster, admin studio oversight | Phi | Chosen over keeping them label-keyed and dormant |
| 2026-11-25 | **Direct creator signup** (`POST /api/v1/auth/register/creator`): creates the creator user and their `Artist`; deletes the user again if the profile can't be saved | Phi | A creator no longer needs a studio. A new endpoint outside P2's "no new endpoints" |
| 2026-11-25 | Consequences of deleting the studio features: **support impersonation removed**, **the subscription/suspension gate removed** (it keyed on the caller's studio), **referral redemption gone** (studio registration applied it) | Claude, **for Phi to confirm** | Each restorable from the seed commit. `SubscriptionRequiredException` stays, unthrown, until Phi confirms |
| 2026-11-25 | **Account deletion keeps the work**: any user may delete their account, never the work others can see | Phi | Built by the risk-areas run (P1.7); Legal L1, L10 |
| 2026-11-25 | E1/E4: site links read `App:BaseUrl` (backend) and `VITE_PUBLIC_URL` (frontend), contact links `VITE_CONTACT_EMAIL`; all unset in production. E3: k8s hosts and `docs/infra` hosts and addresses are placeholders | Claude (prompt E1, E3, E4 defaults) | Open for Phi / Marketing. `App:BaseUrl` reused instead of a new `Site:BaseUrl`: one setting for one host |
| 2026-11-25 | Instagram verification removed with the Instagram sync; `Instagram:TokenEncryptionKey` → `TokenEncryption:Key` | Claude | `AesTokenEncryptor` read its key from the removed section. `cd.yml.inherited` still has the old name |
| 2026-11-25 | The unsigned POK webhook removed | Claude | It only triggered deposit reconciliation |
| 2026-11-26 | Upload keys are `{userId}/…` (were `{studioId}/…`); the presign ownership check, `StoredObjectReferenceReader` and the orphan sweep follow | Claude (P2) | "A caller may only reference their own prefix" keeps its meaning |
| 2026-11-26 | Notifications: admins see platform notices, creators their own, other callers none | Claude (P2) | Without a tenant filter the label-manager branch would have returned every row |
| 2026-11-26 | Promo-code handlers scoped explicitly to the dormant studio | Claude (P2) | They had relied on the tenant filter |
| 2026-11-26 | Dormant handlers find "the caller's studio" through `IDormantStudioContext` (`Studio.OwnerEmail` = caller's email) | Claude (P2) | Stand-in until monetization rekeys billing; not for new code |
| 2026-11-26 | SignalR: hubs add each connection to `user:{userId}`; no `JoinStudio`; `ScheduleHub` kept with no events | Claude (P2) | |
| 2026-11-26 | The bio verification code prefix is `SYNTH-` (was the template's) | Claude (P2) | |
| 2026-11-26 | **Package removals and retentions** (2.1 item 5, removal only when nothing retained references it): **QRCoder removed** (studio QR codes gone); **QuestPDF removed** (its consumers, receipts and invoices, went with the payment reduction; the prompt expected it to stay); **`@nebula-ltd/pok-payments-js` removed** (the checkout widget went with deposits; POK stays server-side); **`libphonenumber-js` removed** (phone fields gone); **Twilio kept** (`NotificationService`'s SMS channel still compiles, E7); **leaflet / react-leaflet kept** (Live Traffic's map); **Stripe.net kept** (dormant Billing). No package added | Claude | Build proves each removal |
| 2026-11-26 | **Feature switches** `Features:<Module>:Enabled` for Billing, Payments, PromoCodes, Referrals (section above); the frontend mirrors them at build time with `VITE_FEATURES_<MODULE>` | Claude (P4) | **Deviation:** the prompt asked to expose them through the existing config endpoint; none exists, so the frontend reads build-time flags instead (flagged) |
| 2026-11-26 | Plans: one seeded core tier, **Free**; the template's Starter, Growth, Premium and retired Pro tiers removed with the retirement step that served Pro | Claude (P4.3) | Fresh baseline, so no database holds them. Free keeps the template's limit columns until the risk-areas run redefines plan limits |
| 2026-11-26 | Live Traffic reads the renamed role keys (`listener`, `creator`, `label_manager`); the traffic history fields are `ListenerCount`, `CreatorCount`, `LabelManagerCount` | Claude (P5) | The tiles had read `client`/`artist`/`owner`, which no role matches since P0, so they always showed 0 |
| 2026-11-26 | Five unthrown tattoo exception types deleted with their middleware mappings and tests (slot booked, consent signed, design approved, duplicate NIPT, manual-reminder quota) | Claude (P6) | Dead since P1 |
| 2026-11-26 | Help rewritten for the shell (25 articles, 21 FAQs); the user manual generated from the same content with the article ids as anchors; tours renamed `listenerTour`, `creatorTour`, `labelManagerTour` (stub, no steps), `adminTour`; the owner-tour facts and client tour flags removed | Claude (P5) | `helpScope.test.ts` guards: no tattoo term, real routes only, manual anchors equal article ids |
| 2026-11-26 | `docs/claude/*` and `docs/infra/*` rewritten: tenant and tattoo rules removed; infra runbooks marked as the template's infrastructure, their hosts and addresses replaced with placeholders, and a personal address removed | Claude (P6) | Prompt section 4: no doc may state a rule the code no longer follows |
| 2026-11-27 | **Confirmed: support impersonation stays removed.** A rebuild is specified in `backlog-impersonation-2026-11-27.md` and must exist before real creators are onboarded; read-only "view as" first | Phi (decisions form, 2026-11-27) | Nothing needs it while there are no users. It keyed on studios, so the seed code can't simply be restored. Auth item: spec only, not built blind |
| 2026-11-27 | **Confirmed: the subscription/suspension gate stays removed; `SubscriptionRequiredException` and its 402 mapping are kept**, unthrown, for the dormant Billing module. Required: an integration test proving a suspended creator cannot write or upload | Phi (decisions form, 2026-11-27) | Billing is dormant with one Free plan. Dormant, not deleted. The suspension half is not covered by the removal; the test pins it |
| 2026-11-27 | **Confirmed: referral redemption stays gone.** Revisit when monetization exists, with self-referral and farming protection from the start | Phi (decisions form, 2026-11-27) | `Referrals` stays dormant behind `Features:Referrals` |
| 2026-11-27 | **Soft delete: keep a non-tenant `DeletedAt` global query filter.** (E5 closed; the interim becomes the decision.) The visibility rule checks status and suspension, the filter enforces deletion, and reading a soft-deleted row needs an approved `IgnoreQueryFilters()` with an admin check | Phi (decisions form, 2026-11-27) | A filter enforces the check once instead of every public read remembering it. Satisfies the soft-delete half of the risk-areas run's Gate G2 (the tenancy half is the 2026-11-24 entry above). The 23 no-op `IgnoreQueryFilters()` calls can be removed in a later cleanup |
| 2026-11-27 | Artist slug: **unique index on `artists.slug`, with soft-deleted slugs staying reserved** | Phi (decisions form, 2026-11-27) | **Built 2026-11-27** (pre-run cleanup P2). *Correction (Claude, P2):* this row first said `ArtistSlugHelper` already counted soft-deleted profiles as occupying a slug; live source filtered them out (`DeletedAt == null`), so P2 changed both slug checks to count them |
| 2026-11-27 | Table names: **snake_case everywhere**; the baseline is regenerated before the risk-areas run | Phi (decisions form, 2026-11-27) | No data exists, so regenerating is cheap. **Applied 2026-11-27** (pre-run cleanup P3) |
| 2026-11-27 | Package advisories NU1902/NU1903 (MySqlConnector 2.4.0, System.Data.SqlClient 4.4.0): fixed in a **small pre-run prompt** with explicit, flagged version bumps | Phi (decisions form, 2026-11-27) | Version bumps are package changes; kept out of the large run so they stay reviewable. **Done 2026-11-27** (pre-run cleanup P4) |
| 2026-11-27 | Review replies: **no screen now**; folded into the tracks work | Phi (decisions form, 2026-11-27) | Reviews move from creators to tracks in the risk-areas run |
| 2026-11-27 | `chore/extraction` goes into main by **squash merge**; the branch is kept for reference | Phi (decisions form, 2026-11-27) | Clean main history. The first branch commits predate removal of a personal address and the template operator's identity: if the repo is ever made public, use a fresh-history repo |
| 2026-11-27 | Legal and Finance questions are sent **when the app moves to a domain**, not now | Phi (decisions form, 2026-11-27) | Differs from the recommendation to send early. Consequence: the risk-areas run builds on the defaults in `questions-for-legal-and-finance-2026-11-24.md`; takedown and moderation fields may need a migration after Legal answers |
| 2026-11-27 | P1: the frontend's dead impersonation remnants removed: three unused `Impersonation*` response types, the unused `ImpersonationSession` RTK tag, and test-fixture keys neither slice has (`impersonation`, `impersonationScopeError`, `impersonationSessionExpired`, `studioSuspended`, `tenantId`). `AdminStudioSummary` stays (dormant Billing still invalidates it); `pendingReferralCode` stays (Phi's call with Referrals) | Claude (pre-run cleanup) | Impersonation stays removed (row above); no user surface |
| 2026-11-27 | P2: `ix_artists_slug` unique and unfiltered; both slug checks count soft-deleted profiles; both writers (`UpdateArtistHandler`, creator sign-up) map a duplicate key on that index (`DuplicateKeyViolation.IsOn`, SQLSTATE 23000 + index name, read through `DbException`) to the check's own 422 "slug already in use"; sign-up still deletes the new account | Claude (pre-run cleanup) | A lost race must never be a 500 or a different error; Application stays free of the MySQL driver |
| 2026-11-27 | P3: table names snake_case through `TableNaming` (a loop at the end of `OnModelCreating`, explicit map for Identity and data-protection tables: `users`, `roles`, `user_roles`, `user_claims`, `user_logins`, `user_tokens`, `role_claims`, `data_protection_keys`); `hangfire_*` and `__EFMigrationsHistory` excluded; columns unchanged; baseline regenerated as `20261127170553_InitialBaseline` + `20261127170616_HangfireSchema` (SQL verbatim) | Claude (pre-run cleanup) | Phi's snake_case decision above; no naming-convention package. Older local databases must be recreated |
| 2026-11-27 | P4: direct `PackageReference` overrides in Infrastructure: `MySqlConnector` 2.4.0 → 2.6.1 (GHSA-473q-m89c-ghf8) and `System.Data.SqlClient` 4.4.0 → 4.8.6 (GHSA-8g2p-5pqh-5jmc, GHSA-98g6-xh36-x2p7) | Claude (pre-run cleanup) | Neither parent (Pomelo 9.0.0, Hangfire.MySqlStorage 2.0.3 → Dapper 1.50.5) has a release with the fix. Remove each pin when its parent ships one |
| 2026-11-27 | P5: `ForwardedHeadersOptions.KnownIPNetworks` replaces the deprecated `KnownNetworks`/`IPNetwork` (ASPDEPR005); rate-limiter tests use the StackExchange.Redis exception overloads with `CommandFlags` (CS0618). Build warnings: 0 | Claude (pre-run cleanup) | One-line equivalents; trusted-proxy behaviour unchanged (`ForwardedHeadersTests`) |
| 2026-11-27 | Risk-areas P1: the prompt's `CreatorProfile` is the existing `Artist`, adapted in place (suspension, `UploadTrustTier`, `AccountDeletedAt`, `DetachFromAccount`); display name = first + last name | Claude (risk-areas P1) | "Adapt if present": renaming the entity and its table would churn every module for no behaviour |
| 2026-11-27 | Risk-areas P1: `Release` and `Track` carry the same non-tenant `DeletedAt` filter as the other soft-deleted entities (eight filters now); public visibility is `CatalogVisibility` alone, which also restates `DeletedAt` | Claude (risk-areas P1) | Follows the 2026-11-27 soft-delete decision; restating keeps the rule right for a query that had to ignore filters |
| 2026-11-27 | Risk-areas P1: a suspended creator's own writes (create/edit release or track, presigned upload) answer **403** with a message naming the suspension; an admin acting on their rows is not refused | Claude (risk-areas P1) | They act on their own rows, so 404 would hide nothing; moderation and support need admin access. The removed subscription gate is not restored (Decisions Log above) |
| 2026-11-27 | Risk-areas P1.7: account deletion deletes the Identity user and private rows (saved images, onboarding state, Help searches, in-app notifications), unlinks traffic events, keeps reviews, conduct reports, support threads and the audit log with names dropped (review author shown as "Deleted account", placeholder), and detaches a creator profile (its work stays public). Password re-confirmation only: OAuth-only accounts can't self-delete yet | Claude (risk-areas P1) | Instructions §7.4 ("deletion keeps the work"); retention of kept rows is L1/F1 (Legal). A fresh-OAuth-sign-in path needs an auth-time claim, which is Auth code, out of the run's scope |
| 2026-11-27 | Risk-areas routes follow the live convention: the prompt's `/api/...` become `/api/v1/...`, its `/api/admin/...` become `/api/v1/platform/...` | Claude (risk-areas P0) | Every live group is versioned and admin endpoints live under `platform` |
| 2026-11-28 | **D11a** Two-step signed play ingestion: `POST /plays/start` writes nothing and returns an HMAC-SHA256 token (track, issue time, device hash, token id, source) with an expiry; `/plays/complete` verifies it, enforces single use in Redis (`SET NX`), checks timing plausibility and writes one `PlayEvent`; counts come from the fraud sweep and aggregation, never the request. Off by default (`Plays:IngestionEnabled`) until the staging load test (`load-tests/play-ingestion.js`) | Claude (risk-areas P4, prompt design choice) | No database write for unverified starts; replay and timing fraud recorded with reason codes; idempotent on `(ClientEventId, TrackId)` |
| 2026-11-28 | **D11b** A taken-down public page (the track, or its release) answers `410 Gone` with no content; every other not-visible state (hidden, draft, suspended creator, deleted) answers `404`. Applies to the public track and release reads, the SEO payload, the crawler shell and the embed | Claude (risk-areas P5/P6, prompt design choice) | Tells search engines to drop removed content while not revealing that hidden or draft content exists. Flagged for Phi |
| 2026-11-28 | **D11c** Audio upload flow is staging → sniff → copy: a server-built incoming key from ids only, completion HEADs the size, sniffs the first bytes, copies to `audio/original/{trackId}/{uuid}.{ext}` and deletes the incoming object; abandoned incoming objects are deleted after 24 h | Claude (risk-areas P3, prompt design choice) | No user input in keys; the type is read from the file, not its name; nothing unverified reaches the original prefix |
| 2026-11-28 | **D11d** (*superseded for detection by AD1–AD8, 2026-11-28; classification still not computed*) No AI detection and no `AiClassification` computation in this run: creators declare provenance and accept a versioned attestation; the classification column stays null | Claude (risk-areas P2, prompt design choice) | Detection vendor (F10) and the classification rule (F15) are open decisions; see docs/specs/ai-detection-vendor.md and ai-classification-rule.md |
| 2026-11-28 | Risk-areas placeholders (all configuration, all flagged in the run report): `Upload:*` limits and multipliers (F5), `Plays:*` thresholds (F8), `Charts:CountAnonymousPlays`/`CountEmbedPlays` false (F7), `Charts:Hype:MaxCreatorPlays` 1000 (F8), `Retention:PlayEventDays` unset (F1), `Plays:UseDeviceCookie` false (F19), `Moderation:AppealWindowDays` 30 (F2), `Moderation:RepeatOffender:*` and `:ReporterAbuse:*` unset (F14), `Seo:MinVisibleItemsToIndex` 3 and shard limits 45,000 URLs / 45 MiB, `AudioCost:MonthlyBudgetUsd` unset (F6), the R2 rate card (verified 2026-11-24), rate limits `upload-*`, `track-create`, `plays`, `report-create`. Policy text is `[PLACEHOLDER: Legal wording pending]` (F2, F3) | Claude (risk-areas run) | Every value can change without code; no default acts on its own (no auto-suspension, no budget pause) |
| 2026-11-28 | Risk-areas P5: the template's conduct reports are adapted in place into `ContentReport` (table renamed, reshaped by a hand-edited migration, old rows kept); reported creators no longer read reports about themselves, they read decisions (moderation notices) | Claude (risk-areas P5) | Prompt P5.1 ("adapt in place"); reporter identity and contact never reach the creator |
| 2026-11-28 | Risk-areas P5: decisions record the creator who owned the target (`CreatorArtistId`), and appeals restore through the decision history (`RestoreTo`/`ReplaceRememberedStatus`), not the target's single remembered status | Claude (risk-areas P5) | Stacked decisions (hidden, then taken down) must unwind exactly in either appeal order |
| 2026-11-28 | Risk-areas P6: public creator pages stay at `/artist/:slug` (`/creator/*` is the private app); one SEO payload feeds the SPA head and the crawler shell; robots.txt disallows only `/api/`, `/hubs/`, `/hangfire`, keeping private app pages crawlable so their `X-Robots-Tag: noindex` is seen | Claude (risk-areas P6) | Deviation from the prompt's "disallow private prefixes" (Google: robots.txt does not keep pages out of the index). The crawler shell is the interim (F11), the main scaling and compliance risk |
| 2026-11-28 | Risk-areas P7: the audio cost gauge's meter is registered from `Program.cs` (`AddOpenTelemetry().WithMetrics(m => m.AddMeter(...))`) instead of editing `OpenTelemetryExtensions` | Claude (risk-areas P7) | The observability setup is out of the run's scope (prompt §3); the registration is additive |
| 2026-11-28 | Risk-areas packages: none added or changed (`git diff --stat f03d284 -- '*.csproj' package.json pnpm-lock.yaml` empty). Playwright's Chromium was installed locally to run e2e (a browser binary, not a dependency) | Claude (risk-areas run) | No package flag |
| 2026-11-28 | Review fixes: every chart snapshot writer (`ChartComputeJob`, `ChartSnapshotRebuildJob`) holds one Hangfire distributed lock, `ChartComputer.LockResource`. Recomputing an older week never supersedes a newer live chart, and a rebuild also recomputes the live week | Claude (post-run review) | `[DisableConcurrentExecution]` locks per job method. A unique index on (type, genre, period, version) would not cover the overall charts, whose `GenreId` is NULL |
| 2026-11-28 | Review fixes: the creator's own quota read (`GET /creator/upload-quota`) returns `maxFileBytes`, so the uploader refuses a file that is too large before a start uses one of the day's uploads. Slug redirects are retargeted to a slug's latest holder, and catalog cache keys are lowercased | Claude (post-run review) | Additive contract field (optional; the admin reads leave it null) |
| 2026-11-28 | **UX1 Public catalog theme.** The After Hours palette extends from the four role layouts to the public **catalog** route families: `/` (signed-out home), `/charts/*`, `/genre/*`, `/track/*`, `/release/*`, `/artist/*`, through one shared public catalog layout carrying `data-theme="after-hours"`. It stays a palette that follows `prefers-color-scheme` (light and dark sets), not a forced dark mode. Sign-in/sign-up, marketing and policy pages, `/discover`, embeds and the crawler shell stay unscoped for now. Supersedes the "public pages keep the unscoped palette" half of the After Hours scoping (index.css, "DEC01") | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | One brand across the catalog and the signed-in app; the existing overlay and toast scoping (`body:has([data-theme])`) already covers dialogs opened from these pages, and every After Hours pair is already measured for AA in both schemes. Not forced dark: benchmarks are dark, but forcing it would override the user's OS setting and needs a new measured palette. Extending to auth, marketing and policy pages is a later, separate call. Spec: `overnight-prompt-public-catalog-ux-2026-11-28.md` P1 |
| 2026-11-28 | **UX2 `/` is the catalog front page for signed-out visitors.** It shows this week's Top 10, Hype 10, Staff picks, the newest tracks and a genre index, built from public reads; the tattoo-studio copy, the "Register your studio" call to action and the studio tagline/meta description are replaced. Signed-in users keep their current role redirects (a listener still lands on `/discover` inside `ClientLayout`, where the onboarding tour mounts) | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | Traffic first: the root URL is the strongest page for search and sharing, and both benchmarks use it for catalog, not marketing. Marketing pages stay at `/features`, `/pricing`, `/faq`. Moving the listener's landing page is deferred because it would bypass the tour's mount point. Final marketing copy is Marketing's; this ships neutral, accurate copy. Spec: P2 |
| 2026-11-28 | **UX3 `/artist/:slug` becomes a music creator page.** It shows the creator's photo, name, bio, verified social links, their publicly visible tracks and releases, and nothing from the template's portfolio, reviews, saved images or view counting. Those backend modules and endpoints are **left in place, unused by this page** (no deletion in this run); the private `/artists/:id` page is unchanged. The new page reads through `CatalogVisibility` (suspended or deleted creator: 404, D11b), and the old `GET /api/v1/public/artists/{slug}` gets the same suspension check | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | A music catalog's creator page is its music (Beatport and Traxsource artist pages); the template portfolio is tattoo-era. The old endpoint ignored `SuspendedAt` (it checks `DeletedAt` only), so a suspended creator's profile stayed readable while their SEO payload answered 404. Whether to delete portfolio, reviews and saved images, and what `/discover` becomes, are separate decisions. Spec: P3 |
| 2026-11-28 | **UX4 `/discover` becomes the music browse page.** Same URL (it stays in the header, the listener's landing page, the listener tour's first step, the sitemap and Help `discover-browse`); it lists every publicly visible track, newest first, filterable by genre, AI generator and vocals mode, with numbered `?page=N` pages. The portfolio image feed goes | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | Reusing the URL keeps every existing link, and turns the listener's landing page into a music page, which settles where listeners land without moving the tour. Benchmark: Traxsource "Just Added", Beatport genre Tracks tab (ui-reference §11). Generator and vocals filters are SynthCrate's deliberate stand-in for BPM/key browsing. Spec: `overnight-prompt-browse-and-template-removal-2026-11-28.md` P2 |
| 2026-11-28 | **UX5 Delete the template's portfolio images, reviews and saved images** (entities, tables, endpoints, handlers, Redis view counter, frontend surfaces, Help), in the same run as UX4. Kept: `Artist.ProfileImageUrl`, bio, social links. **Assumption, to be confirmed by Phi before this branch is deployed anywhere:** no deployed environment holds real rows in these tables or real objects under their storage prefix | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | All three are user content with no moderation path (`ModerationTargetType` has Track, Release, CreatorProfile, Comment, Playlist only), portfolio images accept any URL and show publicly on `/discover`, and none of it is music. Not covered by "dormant, not deleted" (that protects billing and payments). Future comments are designed fresh on the existing `Comment` moderation target. Spec: P3 |
| 2026-11-28 | **UX6 The header's tattoo-pen icon is replaced by a neutral monogram placeholder**: a Bodoni "S" rendered by `Wordmark.tsx` (new `variant="monogram"`), so `font-wordmark` keeps one consumer. The real logo is a design task | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | Below 360px the wordmark is hidden and the icon is the only visible brand element, so it cannot simply be removed. Spec: P1 |
| 2026-11-28 | **UX7 After Hours becomes the palette of every SPA page.** One `data-theme="after-hours"` wrapper inside `#root` (in `main.tsx`), replacing the five per-layout attributes; sign-in, sign-up, marketing, policy, `/discover` and 404 pages are themed too. Embeds and the crawler shell are API-rendered and stay neutral. Still follows `prefers-color-scheme`. Supersedes UX1's scope limit | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | After UX1 the site would switch palettes between the themed home page and the unthemed sign-in page it links to. One wrapper is one source of truth; the overlay and toast selectors already key on `body:has([data-theme])`. Folding the scoped tokens into the defaults is optional later cleanup. Spec: P1 |
| 2026-11-28 | **UX8 Public copy is Marketing's; legal pages are Legal's.** Engineering ships neutral placeholder strings and keeps their list in `docs/claude/copy-placeholders-2026-11-28.md`, including the tattoo-era marketing pages (`/features`, `/faq`, CTA row, 404) and the privacy policy, which this project does not rewrite | Phi, accepting the Engineering Consultation recommendation (chat, 2026-11-28) | Scope: copy polish belongs to Marketing and policy text to Legal; engineering's job is accurate placeholders and one list to replace them from |
| 2026-11-28 | **UX9 Nothing a visitor, user, admin or search engine can see refers to the tattoo-studio product.** `/features` and `/faq` are unpublished (redirect to `/`, out of the sitemap and prerender) until Marketing writes music-catalog pages; `/pricing` and `/refund-policy` are routed only when the Billing switch is on (monetization is dormant and everything is free); the privacy policy and terms keep their structure, lose every tattoo-specific statement, and mark emptied sections "[Pending legal review]" under the existing lawyer-review banner; sign-in/sign-up copy, shared banners, the admin Plans labels, the web manifest, the social-share image, app icons and favicon get neutral placeholders; unused tattoo-era email renderers are deleted. **Not covered:** code inside dormant module folders, internal identifiers (`Studio`, `StudioId`), code comments, tests and migrations, which users never see and which the 2026-11-24 dormant-code decision keeps | Phi (chat, 2026-11-28: "make sure nothing is related to tattoo studio"), scoped by the Engineering Consultation | Search engines and link previews were showing a different product (the share image still reads "TattooOS … tattoo shops", the manifest says "Appointment booking and studio management for tattoo studios"). Unpublishing beats rewriting: copy is Marketing's and policy text Legal's (UX8); both must confirm before anything replaces the placeholders. Spec: `overnight-prompt-tattoo-remnant-removal-2026-11-28.md` |
| 2026-11-28 | **AD1 AI detection vendor: SH Labs now, SoundPatrol later.** A vendor-neutral port (`IAiMusicDetector`) with one real adapter (SH Labs, `POST /api/v1/detect` with a presigned `audioUrl`); SoundPatrol is a spec only (`docs/specs/ai-detection-soundpatrol.md`). Closes F10; supersedes D11d for detection | Phi (chat, 2026-11-28) | SH Labs has a public API and a free plan; Traxsource runs both vendors, and the port keeps that option open. Spec: `overnight-prompt-ai-detection-2026-11-28.md` |
| 2026-11-28 | **AD2 The detection result is public** to everyone (guests, listeners, creators, admins), on the track page only | Phi (chat, 2026-11-28) | **Benchmark divergence:** no peer shows a public numeric AI score (Traxsource shows Human-Made / AI-Assisted labels plus inconclusive and not-scanned states and removes fully AI tracks; Deezer tags; Bandcamp bans). Mitigated by a confidence floor below which the page says "Inconclusive", the scan date and model version, a "can be wrong" line linking to Help, a creator review request and an admin "hide score" override (audited). Not in JSON-LD, meta descriptions, the crawler shell or catalog cards (O3, `docs/specs/ai-detection-public-score-surfaces.md`) |
| 2026-11-28 | **AD3 Detection is on by default** in every environment (`AiDetection:Enabled = true`); without a key or R2 scans wait as "not configured" | Phi (chat, 2026-11-28) | The app is local only today; nothing is sent without a key |
| 2026-11-28 | **AD4 Scan every new upload, and rescan the catalog** every `AiDetection:RescanIntervalDays` (default 30; the setting accepts 15). The first sweep after deploy is the backfill | Phi (chat, 2026-11-28) | The detector improves over time; the admin page shows whether the backlog fits the plan's limits |
| 2026-11-28 | **AD5 The headline number is "AI involvement %"**: the share of analysed 10-second windows whose `spectral_chunks[].ai` ≥ `AiDetection:ChunkAiThreshold` (default 50), rounded to a whole percent. `probability_ai_generated` (the detector's certainty the track is AI) and the mean window score are stored beside it | Consultation recommendation, accepted by Phi | Certainty is not quantity: a fully AI track and a mostly human one with an AI hook can both score 99% certain. The threshold in force is stored per scan so history stays explainable |
| 2026-11-28 | **AD6 Detection never gates, removes, demotes or ranks anything.** No effect on publishing, charts, search, SEO or visibility; mismatches raise moderation flags only | Phi (F10 spec; CLAUDE.md "a flag never acts on its own") | Detectors have error rates; SH Labs' own terms bar using a result as the sole basis for an adverse decision |
| 2026-11-28 | **AD7 Legal review of SH Labs' data terms is a production launch blocker, not a switch.** `AiDetection:VendorTermsReviewed` (default false) drives a non-dismissible banner on the admin page; it blocks nothing | Phi (chat, 2026-11-28) | Creators' audio is sent to the vendor for every scan. SH Labs' privacy policy (23 Nov 2026) says audio is discarded after analysis and not used for training; Legal confirms before launch |
| 2026-11-28 | **AD8 The decision note lives in the prompt** (`overnight-prompt-ai-detection-2026-11-28.md`); no separate ADR file; AD1–AD7 recorded here | Consultation recommendation, accepted by Phi | One place for the reasoning, one log for the decisions |
| 2026-11-29 | **Local dev auto sign-in.** `POST /api/v1/dev/sign-in` (Development + `DevAuth:Enabled` only) signs in as the seeded demo listener, creator or admin; a dev server with `VITE_DEV_AUTO_SIGNIN=true` signs in before the first render (default: creator) and shows a role switcher; the run skill's `start.sh` turns all of it on (`DEV_AUTO_SIGNIN=false` to opt out). The demo creator now gets its creator profile (`cato-demo`) | Phi (chat: "no sign-in at all, local") | Lets the app be tested without signing up. Chosen over switching auth off: real tokens keep RBAC and the ownership guards exercised, and nothing ships: Vite drops the code from production builds (checked: no match in `dist`), and the API never maps the endpoint outside Development |
| 2026-11-29 | **SF1 The run skill's default Vite port is 5099** (`start.sh`, `stop.sh`, `driver.mjs`, `SKILL.md`); `WEB_PORT` still overrides, and `stop.sh` reads only the `WEB_PORT=` line of `.env` | Claude Code (small-fixes, prompt design choice) | 5199 sits in the 5174–5273 range Windows reserves on this machine since 2026-11-29, so the old default failed with `EACCES` |
| 2026-11-29 | **SF2 The Redis quota integration test brings its own Redis** (`redis:7-alpine` via Testcontainers' generic `ContainerBuilder`), relying on the core `Testcontainers` 4.17.0 package that `Testcontainers.MySql` pulls in transitively; no package added | Claude Code (small-fixes, prompt design choice) | Proves the INCR/EXPIRE/rollback and TTL behaviour on a real server, locally and on CI's Docker runner, with no workflow change. If `Testcontainers.MySql` is ever removed, add `Testcontainers` explicitly |
| 2026-11-29 | **SF3 Playwright never reuses a foreign dev server:** with `PLAYWRIGHT_BASE_URL` set it starts no server; otherwise it starts Vite on `PLAYWRIGHT_PORT` (default 5173) with `--strictPort`. It never sets `VITE_DEV_AUTO_SIGNIN` | Claude Code (small-fixes, prompt design choice) | The specs expect to start signed out, and 5173 belongs to another app on this machine. CI sets neither variable, so CI is unchanged |
| 2026-11-30 | **PD1 Push scope:** `chore/small-fixes-2026-11-29` and `docs/dependabot-triage-2026-11-29` are merged into local `main` with these rows and pushed to `origin` once; `fix/wcag-label-in-name-2026-11-29` and `chore/msw-3-2026-11-29` wait for review and go in the next push | Phi (decision form, 2026-11-30 00:43) | Both branches were green and reviewed through their run reports; one push keeps the public history small. Run: `docs/claude/run-report-apply-decisions-2026-11-30.md` |
| 2026-11-30 | **PD2 Stage 4 data gate closed:** no SynthCrate environment has ever held real user data, so the stage 4 migration that drops the template's portfolio, review and saved-image tables needs no data export before a deploy | Phi (decision form, 2026-11-30 00:43) | Only local dev and test databases exist, seeded with demo data |
| 2026-11-30 | **PD3 D11b confirmed by Phi:** a moderation takedown answers `410 Gone`; every other hidden state answers `404` (the D11b row of 2026-11-28 stands unchanged) | Phi (decision form, 2026-11-30 00:43) | Search engines drop a 410 faster, which is what a takedown needs; other hidden states must not reveal that the row exists |
| 2026-11-30 | **PD4 Audio originals go to a separate private bucket** (no public domain, `r2.dev` off), built before the first deployment. Planned, nothing built yet: Desktop writes its own prompt, and Phi creates the second R2 bucket in Cloudflare | Phi (decision form, 2026-11-30 00:43) | Keeps originals off any publicly served bucket by construction (CLAUDE.md: never serve originals publicly) |
| 2026-11-30 | **PD5 robots.txt deviation confirmed by Phi:** robots.txt keeps disallowing only `/api/`, `/hubs/`, `/hangfire`; private app pages stay crawlable so crawlers see their `noindex` (the risk-areas P6 row of 2026-11-28 stands unchanged) | Phi (decision form, 2026-11-30 00:43) | A disallowed page can still be indexed from links without its `noindex` ever being read |
| 2026-11-30 | **PD6 Local AI detection: document only.** The setup notes (`2879fb9`, small-fixes P9) are the whole change; no Development-only fake detector | Phi (decision form, 2026-11-30 00:43) | Detection needs R2 and an SH Labs key; the notes say how to set them locally |
| 2026-11-30 | **PD7 EF Core: stay on EF Core 9 now; move to the Microting MySQL provider as a planned change before launch.** Dependabot #10–#13 (EF Core 10 packages) stay open and untouched. Planned, nothing built yet | Phi (decision form, 2026-11-30 00:43) | Pomelo has no EF Core 10 release; EF Core 9 left support on 2026-11-10, so the provider move is a launch prerequisite, done as its own reviewed change |
| 2026-11-30 | **PD8 MediatR 15.0.0 is taken now** (Dependabot #8). The licence question stays with Finance/Legal and does not block it. No licence key is added | Phi (decision form, 2026-11-30 00:43) | Against the triage's recommendation (ask Finance/Legal first). The repo already runs the dual-licensed 14.3, so 15.0.0 leaves the licence position where it is |
| 2026-11-30 | **PD9 .NET 11 package majors are not taken:** Dependabot #14, #15, #17 are closed, and `.github/dependabot.yml` ignores semver-major updates of `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*` and `Serilog.AspNetCore` until the app moves to a new .NET | Phi (decision form, 2026-11-30 00:43) | These majors track the .NET release; the app is on .NET 10. Remove the ignore rule when the app moves to a new .NET |
| 2026-11-30 | **PD10 The merge-ready Dependabot PRs are merged on GitHub after the push**, one at a time on green checks, in the triage report's order plus PD8: #4, #7, #9, #3, #6, #16, #8. #2 and #5 wait for the WCAG and msw branches | Phi (decision form, 2026-11-30 00:43) | GitHub's documented flow; each PR's checks match what lands |
| 2026-11-30 | **PD10 follow-up: Dependabot #21 merged in place of #4.** Dependabot superseded #4 with #21 after `main` moved: same four NuGet packages, AWSSDK.S3 at 4.1.3 instead of 4.1.2.1. #16 (MySqlConnector 3.0.0) was closed by Dependabot as superseded by #21, which carries 2.6.2, so nothing of #16 was merged | Claude Code (apply-decisions follow-up, design choice) | Same packages, a patch-level difference, green CI on the new `main`; Phi's decision was to take the merge-ready group. Run report: `run-report-apply-decisions-2026-11-30.md` |
| 2026-11-30 | **PD12 The WCAG and msw 3 branches go through PRs, each merged on green checks, WCAG first.** WCAG: PR 25 merged (`3631f0b`). msw 3: PR 27 opened but **not merged**: it conflicts with `main` in `frontend/package.json` and `frontend/pnpm-lock.yaml` (the branch predates the Dependabot bumps of jsdom, signalr, @hookform/resolvers and jest-dom merged at 04:00, and the msw line sits next to the jsdom line). The prompt allowed resolving only conflicts in three shared test files, so P3 stopped | Phi (decision form, 2026-11-30 09:55) | Each change lands with its own CI run. msw 3 needs a merge of `main` into its branch plus a lockfile regeneration, which is a new go-ahead. Run report: `run-report-github-followthrough-2026-11-30.md` |
| 2026-11-30 | **PD13 Dependabot PR 20 (npm minor-and-patch group, 10 updates, axe-core 4.14.1) merged after the WCAG PR, on green checks** (`b0e9ac8`). It was rebased by an `@dependabot rebase` comment after 30 minutes without a rebase | Phi (decision form, 2026-11-30 09:55) | axe-core 4.14 adds `label-content-name-mismatch`, which the WCAG fix satisfies; e2e green on CI |
| 2026-11-30 | **PD14 Stripe.net majors are ignored until monetization work starts:** `.github/dependabot.yml` ignores `Stripe.net` semver-major updates (PR 26, `baf9aee`) and Dependabot PR 22 (Stripe.net 53) is closed with a comment | Phi (decision form, 2026-11-30 09:55) | Billing is dormant; a Stripe.net major needs testing against Stripe test mode, which belongs with the monetization work. Remove the rule then |
| 2026-11-30 | **PD15 Standing pre-approval: a Dependabot PR that bumps MySqlConnector to 3.0.x merges on green checks**, in this or any later run, without a new form. None was open on 2026-11-30 | Phi (decision form, 2026-11-30 09:55) | MySqlConnector 3.0.0 was closed by Dependabot as superseded (PD10 follow-up); the next one can land without waiting for a form |
| 2026-11-30 | **PD16 The flaky PlayIdentity unit test is fixed:** `TheHash_NeverContainsTheAddress_AndDependsOnThePepper` asserts `^[0-9a-f]{64}$` and `NotContain("203.0.113")` instead of `NotContain("203")` (PR 24, `aedad8e`) | Phi (decision form, 2026-11-30 09:55) | The old check matched three hex digits of a random-pepper digest in about 1.5% of runs; a hex digest can't contain a dot. 30/30 local runs green |
| 2026-11-30 | **PD17 The remote branches `release/2026-11-30` and `docs/apply-decisions-followup-2026-11-30` are deleted**, after checking both are merged into `origin/main` | Phi (decision form, 2026-11-30 09:55) | Leftovers of the release PR route (PR 19) and docs PR 23. Auto-deleting head branches after merge stays undecided |
| 2026-11-30 | **PD18 msw 3 lands: PR 27's branch was updated from `main` with a merge commit, the lockfile regenerated, and PR 27 merged on green checks** (`80e7a91`). `package.json` took `main`'s file plus `"msw": "^3.0.7"`; `pnpm-lock.yaml` took `main`'s file, then `pnpm install` (msw 3.0.8 and its own dependencies only). No new `onUnhandledRequest` call site had appeared on `main` (the one `git grep` hit is the explanatory comment in `mswUnhandled.test.ts`). The required "Help stays in sync" check needed a `[skip-help-sync]` marker on the branch tip, added as an empty commit (`5a49727`) instead of a force-push | Phi (decision form, 2026-11-30 12:04) | Test tooling only, no user surface. Dependabot PR 28 (msw 3.0.8) was still open right after the merge; Dependabot closes it on its next check. Run report: `run-report-msw3-pr27-2026-11-30.md` |
| 2026-11-30 | **PD19 GitHub deletes head branches automatically after a merge** (`delete_branch_on_merge = true`), and the six merged branches `fix/flaky-play-identity-test`, `fix/wcag-label-in-name-2026-11-29`, `chore/dependabot-ignore-stripe`, `docs/github-followthrough-2026-11-30`, `chore/local-redis-port` and `chore/run-skill` were deleted from `origin` after `git merge-base --is-ancestor` confirmed each was in `main`. Local copies were left alone | Phi (decision form, 2026-11-30 12:04) | GitHub's own recommendation; a deleted branch can be restored from its PR. PR 27's branch was the first one removed by the setting |
| 2026-11-30 | **PD20 Outside Development and Testing the API refuses to start when Cloudflare R2 is configured but `CloudflareR2:AudioBucketName` is empty** (or names the public bucket). Built in `AudioStorageRegistration.ResolvePlacement` (D9); the message names the setting and `docs/infra/private-audio-bucket.md`, never a bucket or credential | Phi (decision form, 2026-11-30 12:04) | A misconfigured deployment fails at startup instead of quietly putting originals back in the public bucket |
| 2026-11-30 | **PD21 D9 (private audio bucket) and D10 (EF Core 10 with Microting) run now, one after the other after D12, each merged on green checks** | Phi (decision form, 2026-11-30 12:04) | Both were planned before launch; running them now while nothing is deployed keeps each change small and separately tested |
| 2026-11-30 | **PD4 built in code (D9): audio goes only through `IAudioStorage`**, which has no public-URL member (a reflection test enforces it). `R2AudioStorage` composes an `R2Service` on the audio bucket with an empty public URL and its own keyed S3 client `r2-audio`; `NullAudioStorage` when R2 isn't configured. Callers moved: upload start/complete, `HashOriginalJob`, `IncomingAudioCleanupJob`, `AiDetectionDispatchJob` (guard `!audio.IsConfigured`), `AiDetectionReadiness`. Registered by `AddAudioStorage(configuration, environment)` in `Program.cs` next to `AddAudioProcessing`/`AddAiDetection`, not inside `AddInfrastructure` (which has no environment). `PublicBucketAudioGuard` makes the public `R2Service` log a Warning (key prefix only) for any `audio/` key unless the PB1 fallback is active. The risk-areas item "originals share the public bucket" is resolved in code; **creating the bucket, its CORS policy and token is Phi's** (`docs/infra/private-audio-bucket.md`) | Claude Code (private audio bucket, design choice) | "Originals are never served publicly" now holds by construction: no code path holding the audio port can produce a public link. Run report: `run-report-private-audio-bucket-2026-11-30.md` |
| 2026-11-30 | **PB1 In Development and Testing an empty `AudioBucketName` falls back to the public bucket**, with one Warning per process ("Audio is stored in the public bucket; set CloudflareR2:AudioBucketName"), logged when the singleton audio storage is first built | Claude Code (private audio bucket, design choice) | Local work keeps working before Phi creates the bucket. Uploads made under the fallback stay in the public dev bucket and become unreadable once the audio bucket is set (dev data only) |
| 2026-11-30 | **PB2 The audio bucket uses its own scoped token** (`AudioAccessKeyId`/`AudioSecretAccessKey`) when both are set, else the primary token (which must then reach both buckets). Half a pair refuses to start in every environment | Claude Code (private audio bucket, design choice) | Same reasoning as the backup token: the public bucket's token then can't read originals. Half a pair is always a mistake, so it fails loudly instead of silently using the primary token |
| 2026-11-30 | **PB3 Backups cover the audio bucket:** `R2ExportService` runs a second pass over the audio bucket (read through `r2-audio`, written through `r2-backup`) into `audio-bucket/<key>` in the backup bucket, when `AudioBucketName` names a separate bucket. One combined `R2ExportResult`; the "everything failed" throw is checked per pass, after both ran | Claude Code (private audio bucket, design choice) | Without it, moving originals out of the primary bucket would have silently stopped backing them up. Per-pass checking keeps a broken audio token from hiding behind a healthy primary pass |
