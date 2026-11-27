# Template Reuse Audit — Pena e Artë as the base for an AI-music catalog (2026-11-24)

**Requester:** Phi · **Origin:** "I want to build a Beatport-style home for AI-generated music and not start
from scratch — can this repo become a template?" · **Type:** consultation / audit only. Nothing here gets
built from this doc. The next step (if approved) is an extraction overnight prompt, see §8.

**Verified against live source on 2026-11-24** (HEAD `12328c7d`), not against the Feature Module Map alone.
Counts below are from `find`/`grep` on that checkout.

**Scope note.** This audit covers *what in this codebase can be reused and how to separate it*. The new
product's positioning, growth/traffic strategy, and the rights/liability questions around hosting AI music
are out of scope for this project (Marketing and Legal respectively). They show up below only where they
change an engineering decision, and are flagged as such.

**Corrections added 2026-11-24, from a later read-only pass at Pena e Artë `origin/main` `e98f433c`**
(see `overnight-prompt-extraction-2026-11-24.md` for the full table). The body below is left as written.
- `12328c7d` is a feature-branch commit, not on `main` (2 ahead, 11 behind). Counts on `main` differ slightly.
- "222 migrations" (§4.2, §8) is a **file** count: there are **111 migrations**, each with a `.Designer.cs`.
- MailKit (§2, §4.1) is not a package reference; email is Resend only.
- `ArtistOwnershipGuard` (§3) relies on the tenant filter and lets owners and admins through, so it is the
  precedent for the NotFound-before-Forbidden rule, not a complete ownership guard to copy.

---

## 1. Verdict in one paragraph

Fork-and-strip is the right move, and it saves a lot: roughly the whole **platform layer** (auth, RBAC,
middleware, observability, jobs, notifications, file storage, admin back office, Help system, CI/CD, k8s,
test harness, frontend shell) is reusable with renames. Almost the whole **domain layer** is tattoo-specific
and gets deleted. The one hard architectural question is **multi-tenancy**: this repo is tenant-per-studio
with 55 EF Core `HasQueryFilter` registrations, while a music catalog is one public, global catalog with
many uploaders. Carrying tenancy across unchanged would make most catalog reads `IgnoreQueryFilters()`
exceptions. Recommendation (§3): **drop tenant filtering in the new product; keep owner-scoped authorization.**
That's the single biggest refactor in the extraction and the reason to do it once, deliberately, rather than
copy the folder and patch as you go.

---

## 2. What the repo actually is (verified)

| Layer | Contents (live) |
|---|---|
| Solution | `Pena e Arte.slnx`: `Domain`, `Application`, `Infrastructure`, `API`, `Contracts` + `tests/` (UnitTests, IntegrationTests — 624 `.cs` files) |
| Stack (backend) | .NET, EF Core + Pomelo MySQL, MediatR, FluentValidation, ASP.NET Identity + JWT, Hangfire (MySQL storage), Redis (cache, rate limit, SignalR backplane), SignalR, Serilog, OpenTelemetry/Prometheus, VaultSharp, AWSSDK.S3 (R2), Resend + MailKit, Twilio, Stripe.net, QuestPDF, QRCoder, MaxMind GeoIP2, UAParser |
| Stack (frontend) | React + Vite + TS, Redux Toolkit / RTK Query, react-router, react-hook-form + zod, Radix UI + Tailwind (cva/clsx/tailwind-merge), sonner, lucide, @microsoft/signalr, leaflet, POK JS SDK — 259 test files, Playwright e2e |
| Application modules | 45 feature folders (Appointments 38 files, Payments 41, Public 35, Platform 34, Clients 33, Studios 29, Billing 28, Designs 23, Auth 22 …) |
| Domain | 67 entities; all tenant data inherits `TenantEntity` (`Id`, `StudioId`, `CreatedAt`, `UpdatedAt`, `DeletedAt`) |
| Infra / ops | `.github/workflows/{ci,cd,codeql,clock-sweep}.yml`, `docker-compose.yml`, `docker/observability`, `k8s/{base,cluster,observability,overlays}`, `load-tests/staging-baseline.js`, `frontend/nginx.conf.template` (crawler-HTML routing) |

Current tenancy wiring, verbatim from source:

```csharp
// Pena_e_Arte.Domain/Entities/TenantEntity.cs
public abstract class TenantEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid StudioId { get; set; }
    ...
}
```

`TenantMiddleware` reads the `tenant_id` JWT claim into `ICurrentTenant`, enforces subscription access for
non-admins, and gates impersonation tokens. `StudioId` appears in **235 Application files**, including **78
references inside the "generic" modules** (Auth, Notifications, Help, Feedback, Support, Traffic). So even the
reusable parts are studio-aware: extraction is a rename-and-decouple pass, not a copy.

RBAC (`AuthorizationExtensions.cs`): `ClientOnly`, `ClientAndAbove`, `ArtistAndAbove`, `OwnerOnly`, `AdminOnly`,
`ExternalApiAccess`. The role ladder maps cleanly onto a music product (see §3).

---

## 3. The tenancy decision (flag — needs Phi's call before extraction)

| Option | What it means | For | Against |
|---|---|---|---|
| **A. Drop tenant filtering (recommended)** | Remove `TenantEntity`/global filters/`TenantMiddleware` tenant enforcement. Rows that belong to someone carry `OwnerUserId` or `ArtistProfileId`; ownership checked in handlers via a guard (the existing `ArtistOwnershipGuard` is the pattern to copy). Catalog reads are ordinary public queries. | Matches the product: one global catalog, public by default. Kills the `IgnoreQueryFilters()` approval table problem (it already has 58 rows here; a public catalog would add one per read). Simpler for a solo dev. | Loses the "can't forget the tenant" safety net. Must be replaced with ownership tests on every write handler (integration test per command). |
| B. Label-as-tenant | `Studio` → `Label`, `StudioId` → `LabelId`. Artists belong to labels, like Beatport's label-delivery model. | Closest to Beatport's supply side; mechanical rename. | Most AI creators are solo, not labels — you'd auto-create a label per uploader (the repo already does this for solo artists, see `overnight-prompt-solo-independent-artist-2026-08-26.md`). Every public catalog read becomes a filter bypass. |
| C. Keep tenancy only for the back office | Global catalog tables without filters; label/team admin tables tenant-scoped. | Allows label teams later. | Two models in one codebase; premature for a traffic-first MVP. |

Labels can be added later as an optional grouping entity under A. Going from A to B later is a migration;
going from B to A is a rewrite of every handler. **Recommend A.**

Proposed role mapping (keeps the existing policy ladder, renames only):
`client` → **listener**, `artist` → **creator**, `owner` → **label manager** (dormant until labels exist),
`admin` → **platform admin** (unchanged, same B2B back-office expectations as today).

---

## 4. Module classification

**Legend:** ✅ Reuse (rename/decouple only) · 🔁 Adapt (pattern or most code survives, semantics change) · ❌ Drop (tattoo-specific)

### 4.1 Backend — platform layer

| Module (live path) | Verdict | Notes |
|---|---|---|
| `API/Middleware/{ExceptionMiddleware,RequestIdMiddleware,RequestLoggingEnrichment}` | ✅ | Logging keeps `user_id`, `request_id`; `tenant_id` field goes under Option A. |
| `API/Middleware/TenantMiddleware`, `ImpersonationAllowList` | 🔁 | Tenant part removed (A); impersonation gate + subscription gate survive as their own middleware. |
| `API/Extensions/{Authentication,Authorization,Cors,RateLimiting,RedisFixedWindowRateLimiter,OpenTelemetry,ForwardedHeaders,*HealthCheck}` | ✅ | `StripeHealthCheck` stays dormant until monetization. Rate limiting matters more here (upload + play endpoints). |
| `API/Authentication/ApiKeyAuthenticationHandler`, `Application/ExternalApi`, `StudioApiKey` | 🔁 | Becomes the public catalog API for third parties/aggregators. |
| `Application/Auth` (22) + `IdentityService`, `OAuthTokenValidator`, Google/Apple options | ✅ | Strip studio-join/invite flows. |
| `Application/Common/Behaviors/{ValidationBehavior,AuditLogBehavior,PlanLimitBehavior}` | ✅ | `PlanLimitBehavior` + `IPlanLimitService` = ready-made upload quotas per tier. |
| `AuditLogEntry` | ✅ | Already non-tenant (`StudioId` nullable). |
| `Infrastructure/Services/{R2Service,R2ExportService,StoredObjectReferenceReader}`, `Files` module, orphaned-object sweep | ✅ | Presigned upload/read + private storage already built (`overnight-prompt-private-file-storage-2026-11-13.md`). Audio goes here; see §5 for what it lacks. |
| `Hangfire` + `JobScheduler` + job-logging conventions (architecture.md "Jobs: one line per run") | ✅ | Will host transcoding, chart computation, play-fraud sweeps. |
| `RealtimeNotifier`, SignalR hubs, `TrafficHub` | ✅ | Event names in architecture.md "SignalR Event Naming" are tattoo-specific; new vocabulary. |
| `Application/Notifications`, `NotificationService`, `NotificationLog`, `MailKit`, Resend, Twilio, `NotificationPreferenceService`, `MarketingOptOutSigner` | ✅ | SMS likely unneeded at launch; email + in-app stays. |
| `Traffic` module, `TrafficEvent`/`TrafficDailyAggregate`, GeoIP, UA parser | ✅ | Live visitor analytics for the admin — directly useful for a traffic-first launch. Not suitable for play counting (see §5). |
| `Application/Platform` (34) — admin studios, subscriptions, MRR, revenue, impersonation | 🔁 | Admin shell, impersonation, audit views reuse; studio/MRR screens become creator/catalog oversight. Revenue machinery dormant until monetization. |
| `Help`, `HelpSearchLog`, `Onboarding`, `UserOnboardingState` | ✅ | Whole Help system (content + standalone manual + per-role tours + zero-result search analytics) transfers; content rewritten. Keep the CLAUDE.md rule #7 discipline from day one. |
| `Feedback`, `FeedbackReport`, `Support` (escalation) | ✅ | |
| `ConductReports` | 🔁 | Becomes **content reports / takedown requests** (impersonation, rights claims). Shape (non-tenant, target-scoped) already fits. Critical — see §6. |
| `Reviews` | 🔁 | → track comments / ratings, if wanted. |
| `Saved`, `SavedPortfolioImage` | 🔁 | → likes / favorites / "collection". |
| `Social`, `SocialAccountLink`, social-bio verification | 🔁 | → creator verification badge (verified link to the creator's Suno/Udio/YouTube profile). |
| `Referrals`, `ClientReferrals`, `PromoCodes`, `Campaigns` | 🔁 | Referral loops are a cheap growth lever; keep code, park until there's something to reward. |
| `Messaging` (`Conversation`, `ChatMessage`) | 🔁 | Optional creator↔listener DMs; moderation burden — park. |
| `Waitlists` | 🔁 | Pre-launch creator waitlist. |
| `Webhooks` (outbound, signed) | ✅ | |
| `Plans`, `PlanPrice`, `Billing`, `Subscription*`, `StripeBillingService` | 🔁 dormant | Keep schema & code paths off; this is the future "creator pro" tier. |
| `Payments`, `IPaymentProvider`, `PokPaymentProvider`, `SavedPaymentMethod`, `GiftCards` | 🔁 dormant | Interface (`CreatePaymentHoldAsync`/`CaptureAsync`/`RefundAsync`, all take `studioId`) is studio-keyed — rekey when monetization arrives. Track purchases are a different flow from deposits; don't reuse the deposit-hold semantics blindly. |
| `Instagram` sync | ❌ (or park) | Low value for music. |
| `ExchangeRates`, studio currency | 🔁 | Needed only for paid downloads. |
| `Public` (35), `GetPublicStudioQuery`/`GetPublicArtistQuery`, sitemap, `EmbedPage` | 🔁 | Public pages → artist/track/release pages. **The embeddable widget is worth keeping**: an embeddable player is a traffic driver. |

### 4.2 Backend — tattoo domain (drop)

`Appointments`, `BookingDrafts`, `BookingIntake`, `BoothRent`, `ConsentForms`/`ConsentTemplate`/`ConsentFormPdfService`,
`IntakeForms`, `DepositRules`, `Designs`/`DesignApproval`/`DesignRevision`/`DesignShareToken` (share-token *pattern* is
worth copying), `Packages`, `PayModel`, `SessionSplit`, `Services`, `TattooRecord`, `ArtistSchedule`, `ArtistTimeOff`,
`StudioHours`, `StudioClosure`, `ManualReminder`/`Reminders`, `SlotLocker`, `Clients` body map, `Studios` geocoding/map,
`Reports` (industry reports — pattern only), `Contact`, the 222 existing migrations (start a fresh baseline migration).

71 files across Application/Domain/Infrastructure Services mention "tattoo" literally; expect more implicit coupling
(validators, seed data, `TattooStyleValidationExtensions`, `tattoos_for_seeded_data/`).

### 4.3 Frontend

| Area | Verdict | Notes |
|---|---|---|
| `src/app` (store, router, hooks), `shared/api/baseQuery.ts` | ✅ | |
| `shared/components`: `AppSidebar`, `SidebarNav`, `NavDrawer`, `DataTable`, `ErrorBoundary`, `FileUploadField`, `FormErrorSummary`, `OAuthButtons`, `GoogleSignInButton`, `UserMenu`, `UserChip`, `CookieConsentBanner`, `SkipToContent`, `LiveAnnouncement`, `ResourceEmptyState`, `UnsavedChangesGuard`, `ImpersonationBanner`, `StagingBanner`, `PlanLimitBanner`, `SubscriptionGatedButton`, `ImageWithFallback`, `charts`, `ui/` | ✅ | Accessibility and contrast work already done here (`accessibility-audit-2026-09-05.md`, `contrast-audit-2026-09-20.md`) carries over for free. |
| `StudioContextLabel`, `StudioDateTimeNote`, `SoloStudioPublishBanner`, `ArtistModeSwitcher`, `SpecializationsField`, `moneyStudioContext` | ❌ | Studio-specific. |
| `layouts/{Client,Artist,Owner,Admin}Layout` | 🔁 | Same four-role shell; nav content changes. |
| `features/help` (+ `tours/`), `features/feedback`, `features/notifications`, `features/platform` | ✅ / 🔁 | |
| `shared/seo` (`siteRoutes`, `renderRouteHtml`, build-time prerender) + nginx crawler routing | 🔁 | Good base, but see §5: per-track pages need it at catalog scale. |
| `features/{appointments,booking,booth-rent,deposit-rules,designs,forms,session-packages,today,map,clients,services,studios}` | ❌ | |
| `public/user-manual/index.html`, `sw.js`, `manifest.json` | 🔁 | PWA shell reusable. |

---

## 5. What the template does NOT give you (must be built new)

These are engineering gaps, not product strategy. None of them exist anywhere in the repo today.

1. **Audio pipeline.** Upload goes to R2 already, but there's no transcoding (e.g. ffmpeg worker → AAC/Opus
   renditions + HLS segments), no preview-clip generation, no waveform peaks, no loudness normalisation, no BPM/key
   extraction. Needs a worker image with ffmpeg (new container in `docker-compose`/`k8s`) driven by Hangfire.
   **Bandwidth is the real cost driver** — needs a Finance decision on CDN/egress before launch (R2's zero-egress
   pricing helps; verify current terms).
2. **Persistent audio player.** A player that survives route changes (app-level state + a single `<audio>`/MSE
   element), queue, keyboard/media-session controls. Nothing similar exists in the frontend.
3. **Catalog data model.** `Creator`, `Release`, `Track`, `Genre`/sub-genre, `Playlist`/chart, `Follow`, `Play`.
   Plus **AI provenance fields** per track (generator/model, whether vocals are synthetic, human-edited or not,
   disclosure text). This is the product's identity, not an afterthought.
4. **Play counting + charts.** Beatport-style Top 100 / genre / Hype charts need a play-event ingestion path that is
   **fraud-resistant from day one** (dedupe per user/device/window, bot filtering, velocity caps). `TrafficEvent` is
   page-presence analytics, not a fit for this. Deezer reported 85% of streams on AI tracks in 2025 were fake, so
   unprotected charts on an AI-only platform would get gamed almost immediately.
5. **Catalog-scale SEO.** Today: static routes are prerendered at build time, and studio/artist slugs get a crawler
   HTML shell via nginx. A traffic-first catalog needs every track/release/artist/genre page server-rendered or
   prerendered on publish, with `MusicRecording`/`MusicAlbum` schema.org data, a sitemap index split by type, and
   OG audio tags for link previews. This is probably the biggest single lever for the stated goal (traffic), and
   the current SPA + crawler-shell approach doesn't scale to it. Consider a server-rendered public site (separate
   from the authenticated app) as a deliberate divergence from this repo's shape — **flag for decision**.
6. **Moderation tooling.** Admin queue for content reports, impersonation-of-real-artist checks, takedown with
   audit trail, repeat-offender handling. `ConductReports` + `AuditLog` + impersonation give the skeleton only.
7. **Upload abuse controls.** Per-account upload quotas (reuse `PlanLimitBehavior`), duplicate-audio detection
   (acoustic fingerprint), size/duration caps, rate limits on upload endpoints.

---

## 6. Do not build blind (needs a human decision; full spec later, not in the extraction)

| Item | Why it can't be guessed | Owner |
|---|---|---|
| Tenancy model (§3) | Shapes every handler | Phi (engineering) — blocks extraction |
| Uploader terms, rights warranty, takedown procedure (DMCA / EU DSA notice-and-action), what counts as impersonation | Hosting user uploads of AI music is liability-heavy; platforms ban impersonation even where they allow AI | **Legal** |
| Accept "in the style of named artist" prompts/metadata? | Bandcamp's policy explicitly prohibits AI impersonating other artists or styles | Legal + product |
| CDN / storage budget, free-tier upload limits | Audio egress is the dominant cost | **Finance** |
| Future monetization flow (paid downloads vs. subscription vs. tips) and provider | Changes the payment interface rekeying in §4.1 | Finance, then engineering |
| Public site rendering approach (§5.5) | Diverges from this repo's SPA + crawler-shell pattern | Phi (engineering) |
| Where the new repo lives / public vs. private | This repo is public with no LICENSE file; decide license and visibility for the fork | Phi |

---

## 7. Benchmark notes (searched 2026-11-24)

**Supply/demand context (why the gap exists).** Bandcamp banned music made "wholly or in substantial part" by AI
in January 2026 ([TechRepublic](https://www.techrepublic.com/article/news-bandcamp-sweden-ai-music/)). Tidal,
from 15 July 2026, stopped fully AI tracks from earning royalties or direct-to-fan sales and badges them
([Digital Trends](https://www.digitaltrends.com/home-theater/tidal-lays-down-the-rules-for-ai-music-i-wish-spotify-and-everyone-else-would-follow/),
[TNW](https://thenextweb.com/news/tidal-ai-music-demonetization-badge-impersonation-removal)). Deezer tags AI tracks
and keeps them out of algorithmic and editorial recommendations; over 50% of new uploads were fully AI by June 2026
([Paste](https://www.pastemagazine.com/music/deezer/over-half-of-new-deezer-uploads-are-ai-generated),
[SoundGuys](https://www.soundguys.com/nearly-half-of-all-new-music-uploaded-to-deezer-is-ai-generated-156603)).
Supply is plentiful. The engineering risks are fraud and moderation, not content shortage.

**Beatport (structural benchmark).** Overall and genre Top 100, Hype charts for emerging labels, DJ charts and
staff picks; label approval before delivery; store updated weekly, curation by an in-house team
([LabelGrid](https://labelgrid.com/music-distribution-platforms/beatport/), [Beatport labels](https://labels.beatport.com)).
→ The template needs a **curation/featuring admin tool** (new, but fits in the admin shell) and **creator-made
charts/playlists** (new entity).

**Direct competitors already exist** — NAITMIX, Taksym, Audverse (indie, small), plus funded AI-native platforms
ElevenMusic and Mureka that combine creation and listening
([Product Hunt – NAITMIX](https://www.producthunt.com/posts/naitmix),
[Indie Hackers – Taksym](https://www.indiehackers.com/product/taksym),
[MBW – ElevenMusic](https://www.musicbusinessworldwide.com/elevenlabs-officially-launches-elevenmusic-as-streaming-and-ai-creation-platform-with-licensed-remix-model/),
[DMN – Mureka](https://www.digitalmusicnews.com/2026/06/22/mureka-ai-music-platform/)).
None of them look like a Beatport-style curated, genre-charted store. That's the differentiation the
architecture should serve (charts, curation, genre depth), but the positioning call is Marketing's.

**Deliberate divergences to keep explicit:** AI-provenance metadata and moderation-first design have no
Beatport equivalent; they're required by the content category, not by the benchmark.

---

## 8. Recommended extraction approach (for the follow-up overnight prompt)

1. **New repo, fresh history**, seeded from a copy of this checkout. Not a shared NuGet/npm "core" package: with
   one developer and two products, a shared package costs more in versioning than it saves. Revisit if a third
   product appears.
2. **Phase 0 — rename:** solution/namespaces `Pena_e_Arte.*` → new name; frontend package name, brand tokens, `SITE_URL`.
3. **Phase 1 — delete** every ❌ module (backend + frontend + tests + seed data), then build green.
4. **Phase 2 — tenancy** per the §3 decision (Option A: remove `TenantEntity`/filters/tenant claim; add
   ownership guards + an integration test per write command).
5. **Phase 3 — fresh baseline migration** (drop the 222 tattoo migrations).
6. **Phase 4 — park dormant modules** (billing, payments, referrals) behind feature flags, untouched.
7. **Phase 5 — rewrite Help content** (`helpContent.ts`, manual, four tours) for the shell that remains, so the
   template ships with rule #7 already satisfied.
8. Only then start §5 (music-specific build), each as its own overnight prompt.

Also extract **the process, not just the code**: `CLAUDE.md`, `docs/claude/{backend,frontend,database,conventions}.md`,
the overnight-prompt standard, the industry-benchmark rule (with a music benchmark set instead of booking SaaS),
and the Help-sync rule. A large part of this repo's velocity comes from that harness, and it transfers almost
verbatim.

---

## 9. Help-sync verdict for this document

This audit changes nothing user-visible in Pena e Artë: no update to `helpContent.ts`,
`frontend/public/user-manual/index.html`, or any `tours/*.ts` file is needed. The Help system itself is
classified ✅ reusable in §4; the new product's Help content is Phase 5 of §8.
