# Run report: SynthCrate platform extraction

**Prompt:** `docs/claude/overnight-prompt-extraction-2026-11-24.md` · **Branch:** `chore/extraction` (pushed, no PR) ·
**Run:** 2026-11-24 to 2026-11-26, four interactive sessions with Phi available; Phi gave standing permission on
2026-11-26 to run everything to the end.

**Status: complete.** P0 to P6 are done, with the deviations and gaps below. Every suite is green on the final tree
(numbers under "Test counts"). Nothing was deployed and CD stays disabled. Phi still has to confirm three
consequences (impersonation, the subscription gate, referral redemption) and send the Legal/Finance questions.

## Seed

- **Source:** the local Pena e Artë checkout, read-only, `git archive` of **`e98f433ce7e8db95f493da35250721ae4960b0a8`**
  (tracked files only). Seed commit `c2508a9`. No fallback clone was needed.
- **Removed before the first commit (0.3):** `Claude outputs/`, `.claude/`, `.agents/`, `stripe-fixtures/` (restorable from
  the source commit), every `docs/` file except the five `docs/claude/*.md` process docs and `docs/infra/`, and the
  root notes the prompt lists. `.gitleaksignore` emptied. The consultation documents were copied into `docs/claude/`.
- **Secret check (0.4):** `gitleaks dir` over the whole seed tree: 1 finding, the test fixture
  `"valid-secret-key-of-32-bytes-okk"` (`AuthenticationExtensionsTests.cs:47`), not a credential.

## Decisions taken during the run

| When | Decision | By |
|---|---|---|
| 2026-11-25 | **Payments reduced to provider plumbing** instead of kept whole (2.1 item 7): every template payment belonged to an appointment and a client. Deposits, cash, splits, refunds, invoices, client tokens and saved cards deleted; `IPaymentProvider`, POK auth/credential/verification, Stripe billing services, `CardCurrencyGuard`, `PokConnectionCheck`, the POK connect/status and capabilities endpoints kept dormant | Phi |
| 2026-11-25 | Messaging, GiftCards, SavedPaymentMethods, Waitlists, Campaigns and ClientReferrals deleted on the same principle | Claude; **confirmed by Phi, do not restore** |
| 2026-11-25 | **Studio-centric features deleted** (studio page, embed, studio reviews, studio conduct inbox, studio settings, API keys and external API, webhooks, join invites, per-studio notification preferences, studio and solo registration, the roster, admin studio oversight). `Studio` stays with no endpoints | Phi |
| 2026-11-25 | **Direct creator signup** added in P2 (a new endpoint) | Phi |
| 2026-11-25 | **Account deletion keeps the work** others can see; built by the risk-areas run (P1.7) | Phi |
| 2026-11-25 | Consequences of the studio deletion: **support impersonation removed**, **the subscription/suspension gate removed** (prompt P2.3 asked to keep it; it keyed on the caller's studio), **referral redemption gone** | Claude, **for Phi to confirm** |
| 2026-11-26 | Plans keep **one seeded tier, Free** (P4.3); the template's paid tiers and Pro's retirement step removed | Claude |

Every decision and removal also has a line in `architecture.md`'s Decisions Log.

## What was done, per phase

### P0 Rename and make safe

- Seed `c2508a9`; **CD disabled as the second commit** (`67dc7bf`): `cd.yml` → `docs/infra/cd.yml.inherited` with a
  header listing what must change before it is restored.
- Rename by script: `Pena_e_Arte`→`SynthCrate`, `pena_e_arte`/`pena-e-arte`→`synthcrate`, `Pena e Artë`→`SynthCrate`,
  `TattooOS`→`SynthCrate`, `tattooos`→`synthcrate`. Projects, `.csproj` files, `SynthCrate.slnx`, `synthcrate-frontend`.
- After P1 (deviation from the order, so renames weren't reviewed in files P1 deleted): roles and policies
  (`3aaf95e`), the new root `CLAUDE.md`, site and contact links from config (E1, E4), k8s hosts as placeholders (E3),
  and the template operator's legal identity removed from the Terms and Privacy pages.

### P1 Delete the tattoo domain (`4cd5b01`)

Backend modules deleted with their entities, configurations, endpoints, validators, jobs, services and tests:
Appointments, BoothRent, ConsentForms, DepositRules, Designs, IntakeForms, Packages, PayModel, Reminders, Services,
Instagram sync, industry Reports, Contact, Clients, ClientReferrals, the payment flows (above), SavedPaymentMethods,
Messaging, GiftCards, Waitlists, Campaigns; the tattoo parts of Studios and Artists; guest booking, appointment-gated
review and conduct filing, 15 tattoo email templates, the Design/Chat hubs. Frontend features deleted to match; the
router, store and role layouts rewritten. Interim homes: listener `/discover`, creator and label manager
`/artists/me`, admin `/platform`.

### P2 Tenancy: global catalog + ownership guards

1. **Studio-centric features deleted** (`532ca8a`, Phi's decision).
2. **Tenancy removed** (`67a3142`..`08fb8ef`, backend; `351af32`, frontend). `TenantEntity` → `AuditedEntity` (no
   `StudioId`); `ICurrentTenant`, `CurrentTenantService`, `TenantMiddleware`, the `tenant_id` claim and its log
   enrichment, `ArtistOwnershipGuard` deleted. **`OwnershipGuard`** (`Application/Common/Guards`): 404 for a missing
   or someone else's row, admin passes, no filter reliance; used by every retained owned write and non-public read,
   with integration tests proving another user gets 404 (`OwnershipEndpointTests`, the social matrix). Filters are
   `DeletedAt`-only on six entities. Upload keys `{userId}/…`. Dormant handlers resolve their studio through
   `IDormantStudioContext`. SignalR joins `user:{userId}`. Fixed on the way: the notification feed would have shown
   every row to label managers; promo-code handlers had relied on the tenant filter; the review reply policy
   excluded creators. Frontend: no tenant id, no `X-Tenant-Id`, no `JoinStudio`; types follow the new contracts;
   Discover takes no location; the artist page stopped reading fields the server no longer sends (a crash on load).
3. **Direct creator signup** (`351af32`): `POST /api/v1/auth/register/creator` creates the creator user and their
   `Artist`, deleting the user again if the profile can't be saved; page `/creator-register` (noindex).
4. **Packages and a fresh baseline** (`351af32`): see "Packages"; the baseline regenerated after tenancy.

### P3 Fresh baseline migration

The 111 inherited migrations deleted, not squashed. Final history: **`20261126003949_InitialBaseline`** (34 tables;
59 indexes, 19 unique; every foreign key indexed; `StudioId` only on the seven dormant tables) and
**`20261126004023_HangfireSchema`** (the template's Hangfire SQL unchanged, because Hangfire's installer is off). The
integration fixture now applies them with `MigrateAsync()` (database `sctest_{guid}`, so the lock name fits MySQL's
64 characters), and `MigrationDiscoveryTests` pins that the model has no change the migrations miss.

### P4 Dormant modules and Plans (`351af32`)

`Features:<Module>:Enabled` (default false) for Billing, Payments, PromoCodes and Referrals (`FeatureSwitchOptions`,
`MapDormantModules`, `RegisterDormantJobs`). Off: endpoint groups unmapped, recurring jobs removed with
`RemoveIfExists`. `FeatureSwitchMappingTests` proves each group unmapped when off. Plan management stays always on
(`MapPlanEndpoints`); one Free plan seeded. **Frontend: build-time flags `VITE_FEATURES_<MODULE>`** hide the dormant
routes, nav entries, tour steps and queries (deviation 6). With Billing off the admin lands on a plain overview of the
always-on tools. Two queries that still called unmapped Billing endpoints were found and skipped: the label-manager
layout's subscription prefetch and `useSubscriptionGuard` (which every creator-tool page runs).

### P5 Help for the shell that remains (`e3f1278`)

`helpContent.ts`: 25 articles and 21 FAQs about screens that exist (sign-up, sign-in, account, Discover, creator pages,
saving, reviews, support, the creator's profile, portfolio, social verification, conduct reports, notifications,
feedback, the admin tools). The user manual is generated from the same content (one section per article, the id as
the anchor; generator in `extraction-helpers/session3/gen_manual.mjs`, outside the repo). Tours renamed
`listenerTour`, `creatorTour`, `labelManagerTour` (a stub with no steps), `adminTour`; the owner-tour facts and client
tour flags removed from the hook, `HelpMenu` and `OwnerLayout`. `helpScope.test.ts` replaces the template's plan-name
guard: no tattoo-domain term in Help or the manual, every article route is a real route, manual anchors equal article
ids. Checking Help against the screens found and fixed: Live Traffic's role tiles always read 0 (old role keys), the
traffic history fields renamed to the new roles, "Studio response" → "Creator's reply", the notification log's
"External contact" fallback.

### P6 Docs, cleanup, report

- **`architecture.md` rewritten** for what exists (the template's 8,079 lines of its own history stay in the seed
  commit): layers, the feature checklist, data isolation, the switch convention, jobs, SignalR, the Feature Module
  Map, the `IgnoreQueryFilters()` approved-usages table (with the template's numbers, so code comments that cite them
  still resolve), the AllowAnonymous table, and a Decisions Log for every 2.1 item, removal and retention.
- **`backend.md`, `frontend.md`, `database.md`, `conventions.md` rewritten**: tenant, studio, booking and payment rules
  removed or replaced by the ownership rule, the switches and the real schema. Root `CLAUDE.md` corrected where
  tenancy made it stale.
- **`docs/infra/*`** (except `cd.yml.inherited`, the restore source): a header saying each runbook describes the
  template's infrastructure; hosts and addresses replaced with placeholders (`<app-host>`, `<staging-host>`,
  `<media-host>`, `<ops-email>`, ...); **a personal email address removed** from two runbooks, and an operator handle
  from a load-test hostname.
- **Dead code removed:** five unthrown tattoo exceptions with their mappings and tests; dead frontend files (the
  appointment notice window, the artist list card, the studio social card, the conduct-filing role check, the owner
  artist-mode detector, the studio currency picker data, the studio-day and studio-zone formatters, the impersonation
  timer); the studio social subject in the frontend; dead guest-booking types.
- **Defects fixed:** the backend sitemap still listed three deleted `/use/*` pages (404s for search engines) and the
  prerender wrote HTML for them; the FAQ linked to two of them; `ArtistDetailPage` showed management controls to any
  label manager (the server refuses since P2) and still handled the removed Instagram connection and linked to the
  deleted artist list; product copy on sign-in, password reset and Discover still described tattoo studios.
- **Owed tests written:** `ArtistDetailPage` (6, incl. a mutation-checked permission test), `ArtistSocialTab` (5),
  `HeaderActions` (4).
- **e2e suite** (Playwright) rewritten for the shell: see "Test counts".

## Test counts

| Suite | Seed (`e98f433c`) | After P1 | After P2 backend (`08fb8ef`) | **Final** | Notes |
|---|---|---|---|---|---|
| Backend unit | 4,209 | 1,987 | 1,558 | **1,577** | |
| Backend integration | 756 | 339 | 229 | **230** | Local MySQL 8 on 3306 |
| Frontend unit (vitest) | 3,574 passed, 4 failed | 1,696 | — | **1,391 (128 files)** | |
| Frontend e2e (Playwright, light + dark) | not run | not run | — | **122 (61 tests, light and dark)** | |

**Tests deleted with their subject, by phase** (section 4): P1 most of the drop above (tests of deleted modules); P2
the studio, roster, impersonation, webhook, API-key, join-invite, suspension and preference tests, and
`ArtistOwnershipGuard`'s; P4 the reconciler tests for the removed paid tiers and Pro's retirement (rewritten for Free);
P5 `planNamesInDocs` (replaced by `helpScope`); P6 the slot-booked and design-approved middleware tests, the
studio-day, currency, artist-context, notice-window and studio-social-card tests, the picker tests (with the pickers),
and four e2e specs whose every page was deleted (`critical-paths-additional`, `narrow-screens`, `page-breakpoints`,
`shared-chrome-and-state`).

**Recorded exception, now closed:** three test files were deleted in P1 although their subject survived
(`ArtistDetailPage`, `ArtistSocialTab`, `HeaderActions`); their replacements are written (above).

**Flake, recorded:** one backend unit run on 2026-11-26 had a single failure whose name scrolled out of the captured
output; the next three full runs were clean (1,577 each). The template documents a known timing-sensitive Redis
test (`RedisConnectionWait`); this was not confirmed to be it.

## Counts

Allowed residual places per section 4 (this report, the Decisions Log, the audit, the prompt copies, the dormant list,
and `docs/infra/cd.yml.inherited`) are excluded.

| Fact | Seed (`e98f433c`) | Final |
|---|---|---|
| Tracked files | 2,997 after 0.3 | 1,305 |
| Entity files | 72 | 26 |
| `HasQueryFilter` calls (production) | 57 | 6 (soft-delete only) |
| `IgnoreQueryFilters()` calls (production, code only) | 230 | 43 (20 effective, 23 no-ops on unfiltered entities) |
| Files with `ICurrentTenant` / `TenantEntity` | 296 | 0 |
| Production `.cs` files with `StudioId` | — | 79 (all dormant; list below) |
| Residual `Pena_e_Arte` / `Pena e Art` | 2,203 / 108 files | 0 / 0 |
| Residual `tattooos` / `TattooOS` | 166 files | 0 |
| Residual `tattoo` (any case) | — | 84 files, 209 lines: provenance comments, the marketing and legal pages (E2, L0), the portfolio style and category taxonomy, test fixtures |
| Quoted role strings `"client"`/`"artist"`/`"owner"` | 751 | 14 lines, none a role (a URL segment, the review target, plan copy, a Help keyword, test fixture names) |
| Old policy names | — | 0 |

The `IgnoreQueryFilters()` count method: `git grep` for the call in non-test `.cs` files, comment text excluded (the
interim report's 279/101 counted comment mentions too). 230 at the seed → 77 after P1 → 54 after P2 step 1 → 43. The
11 removed during tenancy each went with the studio query it belonged to; no surviving query lost its call.

## Packages (2.1 item 5)

| Package | Outcome | Reason |
|---|---|---|
| QRCoder | **removed** | Studio QR codes deleted |
| QuestPDF | **removed** | Its consumers (receipts, invoices) went with the payment reduction; the prompt expected it to stay |
| `@nebula-ltd/pok-payments-js` | **removed** | The checkout widget went with deposits; POK remains server-side |
| `libphonenumber-js` | **removed** | Phone fields deleted |
| Twilio | kept | `NotificationService`'s SMS channel (E7) |
| leaflet, react-leaflet | kept | Live Traffic's map |
| Stripe.net | kept | Dormant Billing |

No package was added.

## Deviations from the prompt

1. **Payments** reduced to plumbing instead of kept whole (Phi).
2. **Messaging, GiftCards, SavedPaymentMethods, Waitlists, Campaigns** deleted rather than kept (confirmed by Phi).
3. **Roles rename, the config links and `CLAUDE.md`** done after P1 rather than in P0.
4. **P3 pulled forward** into P1, then regenerated after tenancy; Hangfire's schema kept as its own migration.
5. **The subscription gate** removed rather than kept (prompt P2.3), with impersonation and referral redemption;
   for Phi to confirm.
6. **No config endpoint exists** (P4.4), so the frontend reads build-time `VITE_FEATURES_*` flags instead of exposing
   the server's switches; the two are kept in step by deployment configuration. Flagged.
7. **`App:BaseUrl`, not a new `Site:BaseUrl`** (E1): the template already had the setting with E1's shape.
8. **`Instagram:TokenEncryptionKey` → `TokenEncryption:Key`**; Instagram verification went with the sync.
9. **Unsigned POK webhook removed** (it only triggered deposit reconciliation).
10. **P2 added an endpoint** (creator signup) by Phi's decision, outside "no new endpoints".
11. **Docs:** `architecture.md` rewritten rather than pruned, because none of its history described this code;
    `docs/infra` runbooks kept with placeholders and a header rather than rewritten, since hosting is E3.

## E1-E7 (open decisions)

| # | Status |
|---|---|
| E1 Production domain | Stubbed: `App:BaseUrl` (backend), `VITE_PUBLIC_URL` (frontend), both `http://localhost:5173` when unset; `robots.txt` has no Sitemap line yet. Open for Phi / Marketing |
| E2 Brand tokens | Inherited tokens and fonts kept; wordmark text "SynthCrate". Marketing pages (Home, Features, Pricing, FAQ) and the default page title and social-preview text in `frontend/index.html` ("booking & studio management for tattoo shops") still carry the template's copy. Open for Marketing |
| E3 Hosting | k8s and `docs/infra` hosts are placeholders; namespace `synthcrate`; nothing applied. Open for Phi |
| E4 Contact emails | `VITE_CONTACT_EMAIL` unset; contact links go to `/contact`, which says none is set. Open for Phi |
| E5 Soft-delete method | Interim applied: six `DeletedAt` filters, every `IgnoreQueryFilters()` kept. The risk-areas Gate G2 needs the answer |
| E6 Clients/Artists/dashboard | Clients deleted; Artists reduced to the creator profile; owner dashboard deleted; admin dashboard kept (Billing view behind the switch) |
| E7 SMS channel | Kept: `NotificationService` compiles with Twilio |

## Help surfaces changed

`frontend/src/features/help/helpContent.ts` (rewritten), `frontend/public/user-manual/index.html` (regenerated),
`frontend/src/features/help/tours/*` (renamed and rewritten), `HelpMenu.tsx` and `useOnboardingTour.tsx` (tour props).

## Known gaps

- **Review replies have no UI.** `POST /api/v1/reviews/{id}/respond` exists (`CreatorAndAbove`, ownership-checked), but
  no page passes `canRespond` to `ReviewSection`, so a creator can't reply. Help doesn't describe it.
- **No conduct-report filing** (endpoint or UI): filing was appointment-gated and went with appointments. Admins and
  the reported creator still see reports; the filing flow is the risk-areas run's moderation work.
- **Legal pages describe the template**: Terms, Privacy and Refund Policy still describe tattoo bookings and deposits.
  Legal's to rewrite (L0 and the questions document). The marketing pages likewise (E2).
- **Portfolio taxonomy is tattoo-shaped**: style and category options ("Fresh Tattoo", "Blackwork", ...) and some
  feed labels ("Tattoo by ...") come from the template's `TattooStyle`/`PortfolioImageCategory` constants. The
  risk-areas run replaces portfolios with tracks.
- **`ix_artists_slug` is not unique**: slug uniqueness is checked in code, so two simultaneous saves could collide.
- **The `admin-list-p95-slow` Grafana alert** (`k8s/observability/grafana-alerting-configmap.yaml`) watches the
  deleted studio list and the dormant subscriptions list, so it can't fire. Not edited (nothing in `k8s/` is applied
  until E3).
- **Inherited table-name inconsistency**: some tables snake_case, some PascalCase (database.md).
- **`SubscriptionRequiredException`** has no thrower since the gate went; kept until Phi confirms the gate's removal.
- **Account deletion** isn't possible today (the template's flow worked on Client rows); the risk-areas run builds it
  (P1.7) under Phi's rule.
- **Build warnings are the template's**: NU1902/NU1903 advisories (MySqlConnector 2.4.0, System.Data.SqlClient 4.4.0),
  ASPDEPR005 in `ForwardedHeadersOptionsBuilder`, CS0618 in `RedisFixedWindowRateLimiterTests`. None in a file the
  extraction introduced; no new warning.
- **`ScheduleHub`** is kept with no events (the default user channel).

## Studio-keyed code kept dormant

Every `.cs` file still containing `StudioId` (migrations excluded), one per line, with its module: **79 production
files and 68 test files**. All production files belong to the dormant Billing/Subscriptions, Payments plumbing,
PromoCodes and Referrals modules, their contracts and entities, the persistence configuration for them, or
`IDormantStudioContext`.

- `SynthCrate.API/Endpoints/BillingEndpoints.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.API/Endpoints/PaymentEndpoints.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Billing/Commands/ActivateCheckoutSubscriptionCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/ActivateSubscriptionManuallyCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/CancelMySubscriptionCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/CancelPlanChangeCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/ChangePlanCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/CreateBillingPortal/CreateBillingPortalHandler.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/CreateSubscriptionCheckoutCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/CreateSubscriptionCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Commands/HandleInvoicePaidCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Queries/GetCancellationQuoteQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Queries/GetSubscriptionQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/Validators/ActivateSubscriptionManuallyValidator.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Billing/YearlyRefundIssuer.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Payments/Commands/ConnectPokAccountCommand.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Payments/PokConnectionCheck.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Payments/Queries/GetPaymentCapabilitiesQuery.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Payments/Queries/GetPokConnectionStatusQuery.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Payments/Validators/ConnectPokAccountValidator.cs` — Payments plumbing (dormant)
- `SynthCrate.Application/Platform/Commands/AdminGenerateReferralCodeCommand.cs` — Referrals (dormant)
- `SynthCrate.Application/Platform/Commands/BackfillSubscriptionBilledAmountsCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Commands/CancelSubscriptionCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Commands/ExtendTrialCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Commands/ReactivateReferralCodeCommand.cs` — Referrals (dormant)
- `SynthCrate.Application/Platform/Commands/SetDunningExclusionCommand.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Queries/GetAdminCancellationQuoteQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Queries/GetFailedSubscriptionRefundsQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Queries/GetPlanUsageReportQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Queries/GetPlatformReferralCodesQuery.cs` — Referrals (dormant)
- `SynthCrate.Application/Platform/Queries/GetPlatformSubscriptionsQuery.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Revenue/MrrInputLoader.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/Platform/Revenue/RevenueEventRecorder.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Application/PromoCodes/Commands/CreatePromoCodeCommand.cs` — PromoCodes (dormant)
- `SynthCrate.Application/PromoCodes/Commands/DeletePromoCodeCommand.cs` — PromoCodes (dormant)
- `SynthCrate.Application/PromoCodes/Commands/UpdatePromoCodeCommand.cs` — PromoCodes (dormant)
- `SynthCrate.Application/PromoCodes/Queries/GetPromoCodeQuery.cs` — PromoCodes (dormant)
- `SynthCrate.Application/PromoCodes/Queries/GetPromoCodesQuery.cs` — PromoCodes (dormant)
- `SynthCrate.Application/Referrals/Commands/GenerateReferralCodeCommand.cs` — Referrals (dormant)
- `SynthCrate.Application/Referrals/Queries/GetReferralCodeQuery.cs` — Referrals (dormant)
- `SynthCrate.Application/Referrals/Queries/GetReferralStatsQuery.cs` — Referrals (dormant)
- `SynthCrate.Contracts/Responses/BackfillSubscriptionBilledAmountsResponse.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Contracts/Responses/FailedSubscriptionRefundResponse.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Contracts/Responses/PlanUsageReportResponse.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Contracts/Responses/PlatformReferralCodeResponse.cs` — Referrals (dormant)
- `SynthCrate.Contracts/Responses/PlatformSubscriptionResponse.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Contracts/Responses/PromoCodeResponse.cs` — PromoCodes (dormant)
- `SynthCrate.Contracts/Responses/SubscriptionResponse.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Domain/Entities/PromoCode.cs` — PromoCodes (dormant)
- `SynthCrate.Domain/Entities/ReferralCode.cs` — Referrals (dormant)
- `SynthCrate.Domain/Entities/ReferralRedemption.cs` — Referrals (dormant)
- `SynthCrate.Domain/Entities/StudioCredentialRef.cs` — Payments plumbing (dormant)
- `SynthCrate.Domain/Entities/Subscription.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Domain/Entities/SubscriptionInvoicePayment.cs` — Payments plumbing (dormant)
- `SynthCrate.Domain/Entities/SubscriptionRefund.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Domain/Entities/SubscriptionRevenueEvent.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Domain/Interfaces/IDormantStudioContext.cs` — Dormant studio stand-in (P2)
- `SynthCrate.Domain/Interfaces/IPaymentProvider.cs` — Payments plumbing (dormant)
- `SynthCrate.Infrastructure/Jobs/GracePeriodEndJob.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Jobs/PastDueReminderJob.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Jobs/StorageReconciliationJob.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Jobs/TrialExpiryJob.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Jobs/TrialExpiryWarningJob.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Persistence/AppDbContext.cs` — Persistence (configures the dormant entities)
- `SynthCrate.Infrastructure/Persistence/Configurations/PromoCodeConfiguration.cs` — PromoCodes (dormant)
- `SynthCrate.Infrastructure/Persistence/Configurations/ReferralCodeConfiguration.cs` — Referrals (dormant)
- `SynthCrate.Infrastructure/Persistence/Configurations/ReferralRedemptionConfiguration.cs` — Referrals (dormant)
- `SynthCrate.Infrastructure/Persistence/Configurations/SubscriptionConfiguration.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Persistence/Configurations/SubscriptionInvoicePaymentConfiguration.cs` — Payments plumbing (dormant)
- `SynthCrate.Infrastructure/Persistence/Configurations/SubscriptionRefundConfiguration.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Persistence/Seed/StripeDemoSeeder.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Services/DormantStudioContext.cs` — Dormant studio stand-in (P2)
- `SynthCrate.Infrastructure/Services/PlanLimitService.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Services/Pok/PokAuthClient.cs` — Payments plumbing (dormant)
- `SynthCrate.Infrastructure/Services/Pok/PokCardTokenService.cs` — Payments plumbing (dormant)
- `SynthCrate.Infrastructure/Services/PokPaymentProvider.cs` — Payments plumbing (dormant)
- `SynthCrate.Infrastructure/Services/ReferralRewardService.cs` — Referrals (dormant)
- `SynthCrate.Infrastructure/Services/SubscriptionAccessService.cs` — Billing / Subscriptions (dormant)
- `SynthCrate.Infrastructure/Services/SubscriptionCacheInvalidationInterceptor.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Application/AdminSubscriptionConsequenceIntegrationTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Application/BillingHandlerIntegrationTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Application/PlatformReferralIntegrationTests.cs` — Referrals (dormant)
- `tests/SynthCrate.IntegrationTests/Application/PlatformScopedReadsIntegrationTests.cs` — Billing admin reads (dormant)
- `tests/SynthCrate.IntegrationTests/Application/PlatformStatsIntegrationTests.cs` — platform stats, counts studios and subscriptions (dormant data)
- `tests/SynthCrate.IntegrationTests/Application/PromoCodeHandlerIntegrationTests.cs` — PromoCodes (dormant)
- `tests/SynthCrate.IntegrationTests/Application/ReferralFlowIntegrationTests.cs` — Referrals (dormant)
- `tests/SynthCrate.IntegrationTests/Endpoints/RevenueLedgerEndpointTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Infrastructure/GlobalCatalogFilterTests.cs` — test that asserts no filter mentions StudioId
- `tests/SynthCrate.IntegrationTests/Infrastructure/GracePeriodEndJobTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Infrastructure/PokCredentialResolutionIntegrationTests.cs` — Payments plumbing (dormant)
- `tests/SynthCrate.IntegrationTests/Infrastructure/TrialExpiryJobTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.IntegrationTests/Infrastructure/TrialExpiryWarningJobTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/ActivateCheckoutSubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/ActivateSubscriptionManuallyHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/CancelMySubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/CancelPlanChangeHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/ChangePlanHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/CreateBillingPortalHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/CreateSubscriptionCheckoutHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/CreateSubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/DeletePlanHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/GetCancellationQuoteHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/GetPlansHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/GetSubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/HandleInvoicePaidHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/HandleRefundUpdatedHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/HandleSubscriptionDeletedHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/HandleSubscriptionUpdatedHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/KeepMySubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/PlanLimitServiceTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/UpdatePlanHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Billing/YearlyRefundIssuerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Common/AdminMutationsAuditTests.cs` — audit of dormant referral and subscription admin actions
- `tests/SynthCrate.UnitTests/Helpers/FakeDbContext.cs` — Persistence (configures the dormant entities)
- `tests/SynthCrate.UnitTests/Jobs/PastDueReminderJobTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Notifications/GetNotificationsHandlerTests.cs` — notifications test (local variable names only)
- `tests/SynthCrate.UnitTests/Payments/ConnectPokAccountHandlerTests.cs` — Payments plumbing (dormant)
- `tests/SynthCrate.UnitTests/Payments/GetPaymentCapabilitiesHandlerTests.cs` — Payments plumbing (dormant)
- `tests/SynthCrate.UnitTests/Payments/GetPokConnectionStatusHandlerTests.cs` — Payments plumbing (dormant)
- `tests/SynthCrate.UnitTests/Platform/AdminGenerateReferralCodeHandlerTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Platform/AdminSubscriptionConsequenceTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/BackfillRevenueLedgerHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/BackfillSubscriptionBilledAmountsHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/CancelSubscriptionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/CancelSubscriptionValidatorTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/DeactivateReferralCodeHandlerTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Platform/DeleteReferralCodeHandlerTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Platform/ExtendTrialHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/GetMrrHistoryHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/GetMrrMovementsHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/GetPlanUsageReportHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/GetPlatformStatsHandlerTests.cs` — platform stats, counts studios and subscriptions (dormant data)
- `tests/SynthCrate.UnitTests/Platform/GetRevenueRetentionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/ReactivateReferralCodeHandlerTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Platform/Revenue/RevenueEventRecorderTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/Revenue/RevenueLedgerRulesTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/SetDunningExclusionHandlerTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/Platform/YearlyRefundCalculatorTests.cs` — Billing / Subscriptions (dormant)
- `tests/SynthCrate.UnitTests/PromoCodes/CreatePromoCodeHandlerTests.cs` — PromoCodes (dormant)
- `tests/SynthCrate.UnitTests/PromoCodes/DeletePromoCodeHandlerTests.cs` — PromoCodes (dormant)
- `tests/SynthCrate.UnitTests/PromoCodes/GetPromoCodesHandlerTests.cs` — PromoCodes (dormant)
- `tests/SynthCrate.UnitTests/PromoCodes/UpdatePromoCodeHandlerTests.cs` — PromoCodes (dormant)
- `tests/SynthCrate.UnitTests/Referrals/CreateSubscriptionDiscountTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Referrals/GenerateReferralCodeHandlerTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Referrals/ReferralRewardServiceTests.cs` — Referrals (dormant)
- `tests/SynthCrate.UnitTests/Services/PokCardTokenServiceTests.cs` — Payments plumbing (dormant)
- `tests/SynthCrate.UnitTests/Services/PokPaymentProviderTests.cs` — Payments plumbing (dormant)

## Self-check

| Check | Result |
|---|---|
| CD is not a live workflow; no image name, host, runner label or email from Pena e Artë outside the allowed places | **True.** `.github/workflows` holds `ci.yml`, `clock-sweep.yml`, `codeql.yml`, all on `ubuntu-latest`; CD is `docs/infra/cd.yml.inherited`. Hosts and addresses in `k8s/` and `docs/infra/` are placeholders. Two CI comments still cite template ticket ids (`PENA-106`, `PENA-107`) as provenance; they name no host, image or address |
| Build clean, zero new warnings, all tests green | **True.** 0 errors; the 32 warnings are all the template's (listed under Known gaps). Test totals above |
| `TenantEntity` and `ICurrentTenant` gone; `StudioId` only on the dormant list | **True.** 0 files; every `StudioId` file is listed below |
| Every retained endpoint has its renamed policy; no role string `client`/`artist`/`owner` remains | **True.** Old policy names 0; the remaining quoted strings are not roles (Counts) |
| Ownership tests exist for every retained owned write and non-public read | **True.** `OwnershipEndpointTests`, `ArtistSocialEndpointAuthorizationTests`, plus the feedback, conduct-report, notification and saved-image handler tests |
| No package added; every removal has a Decisions Log line | **True** (Packages) |
| Fresh baseline migration applies in the integration fixture | **True.** `MigrateAsync()` in `DatabaseFixture`; `MigrationDiscoveryTests` pins no pending model change |
| Help, manual and tours describe only what exists | **True**, guarded by `helpScope.test.ts`. Outside Help, product copy was neutralised; marketing and legal pages are E2/L0 |
| No secret in the tree (0.4 re-run on the final tree) | **True.** `gitleaks dir` over the final tree: 1 finding, the same known test fixture as at the seed (`AuthenticationExtensionsTests.cs:47`). Commit-range scans: no leaks |

## Verify locally

```bash
dotnet build SynthCrate.slnx
dotnet format SynthCrate.slnx --verify-no-changes
dotnet test tests/SynthCrate.UnitTests
dotnet test tests/SynthCrate.IntegrationTests        # a local MySQL 8 on 3306 (root/root), or Docker
cd frontend && pnpm install --frozen-lockfile && pnpm exec tsc -b && pnpm lint && pnpm test
pnpm dev &   # then, in another shell:
pnpm exec playwright test                             # reuses the running dev server outside CI
```

## What's next

1. Phi: confirm impersonation, the subscription gate and referral redemption; send the Legal/Finance questions
   (`/send-to-project`); decide E1-E5.
2. Open a PR from `chore/extraction` once Phi has looked at it; the branch is pushed, not merged.
3. The risk-areas run (`docs/claude/overnight-prompt-risk-areas-2026-11-24.md`), which needs E5 for Gate G2 and reads
   the dormant list above for G1.
