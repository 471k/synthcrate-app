# Run report: tattoo remnant removal (UX9), 2026-11-28

Prompt: `docs/claude/overnight-prompt-tattoo-remnant-removal-2026-11-28.md`. Branch `chore/tattoo-remnant-removal` from
`main` at `38da029` (stage 5 of `overnight-runbook-2026-11-28.md`). Not pushed; no PR.

## Progress

- [x] P1 Unpublish the tattoo-era marketing pages
- [x] P2 Neutral copy on live screens
- [x] P3 Brand assets (placeholders)
- [ ] P4 Legal pages: remove tattoo-specific statements
- [ ] P5 Dead tattoo-era email code
- [ ] P6 Close

## §0.1 Git and gate

`git status --short` was empty, so no checkpoint commit. The gate passed: `main` has `PublicCreatorPage.tsx` and
`AppThemeScope.tsx` and no `PortfolioFeed.tsx` (the public-catalog run is merged at `aa06be9`, the browse run at
`38da029`). Branch created fresh.

## §0.2 Baseline

`main` at `38da029` has exactly the tree of `feat/browse-and-template-removal` at `a75d2f1`, on which the runbook's
stage 4 gate had just run every suite. These match the browse run's final counts:

| Suite | Result |
|---|---|
| Release build | 0 errors, 0 warnings |
| Unit | 1,805 passed |
| Integration (Docker MySQL) | 333 passed |
| Frontend `tsc -b` | clean |
| Frontend lint | 0 errors, 7 warnings |
| Vitest | 1,408 passed in 138 files |
| Playwright (both colour-scheme projects) | 172 passed |

Local note: port 5173 is another app on this machine; e2e runs use SynthCrate's Vite on 5199 with
`PLAYWRIGHT_BASE_URL=http://localhost:5199`.

## §0.3 Audit list before any change (`main` 38da029)

The audit command returned **1076 hits**. A script split them first (comment lines, identifiers and log
templates vs string literals and JSX text), then every string literal and JSX text hit was read by hand.

**Visible (rendered with every feature switch off) — each must be gone by P6:**

| Where | What | Handled in |
|---|---|---|
| `frontend/src/features/public/components/FeaturesPage.tsx` | whole page (booking, deposits, consent forms, studio pages) | P1 delete, redirect |
| `frontend/src/features/public/components/FaqPage.tsx` | whole page (tattoo-studio software, commission, deposits, "Register your studio") | P1 delete, redirect |
| `frontend/src/features/public/components/MarketingCtaRow.tsx:24` | "Register your studio" | P1 delete |
| `frontend/src/features/public/components/PricingPage.tsx:57-58` | "Pick a plan for your studio. There is no commission on your bookings…" | P1 route only with billing on |
| `frontend/src/features/public/planHighlights.ts:29-30` | "Unlimited appointments" / "Up to N appointments per month" (pricing cards) | P1 (renders only on /pricing, billing on) |
| `frontend/src/features/public/components/RefundPolicyPage.tsx` | studio subscription refunds, deposits, bookings | P1 route and footer link only with billing on |
| `frontend/src/shared/seo/siteRoutes.ts:33,37,42,62` | meta descriptions of /features, /pricing, /faq, /refund-policy | P1 |
| `frontend/src/features/auth/components/LoginPage.tsx:128` | "Run your studio. Book clients. Manage your team." | P2 |
| `frontend/src/features/auth/components/ClientRegisterPage.tsx:146,153` | "Create a client account to book appointments." / "Free client account — book, track, and manage your appointments." | P2 |
| `frontend/src/features/public/components/NotFoundPage.tsx:36` | "Discover studios" | P2 |
| `frontend/src/shared/components/ReadOnlyBanner.tsx:12,14` | studio subscription / "book or change an appointment" | P2 |
| `frontend/src/shared/components/PlanLimitBanner.tsx:24` | "Ask the studio owner to upgrade the plan." | P2 |
| `frontend/src/shared/api/baseQuery.ts:158,165` | "Your studio is in read-only mode." / "This studio's plan limit was reached." | P2 |
| `frontend/src/features/platform/components/HelpInsightsPage.tsx:68` | "What studio users searched for…" | P2 |
| `frontend/src/features/platform/components/PlanManagementPage.tsx:91,125,126,165,242` | "artists" / "appts/mo", "N studio(s) subscribed", "Create your first plan to allow studios to subscribe." | P2 |
| `frontend/src/features/platform/components/PlanEditPage.tsx:478` | "Appointments/mo" input (with "Artists" and locations) | P2 hide |
| `frontend/public/manifest.json:4` | "Appointment booking and studio management for tattoo studios." | P2 |
| `frontend/src/features/public/components/PublicPageHeader.tsx:124` | **not in the prompt:** signed-in account menu "Book appointment" → `/book` (no such route) | P2 remove the item |
| `SynthCrate.Application/Plans/Commands/UpdatePlanCommand.cs:75` | **not in the prompt:** "N subscribed studio(s) on this …" | **Reclassified dormant-only in P2:** thrown only when un-snapshotted `Subscription` rows exist, and only the dormant Billing module creates them; left unchanged |
| `frontend/scripts/generate-og-image.mjs:17-18 and frontend/public/og-image.png, icons, favicon` | TattooOS share image, "T" icons, Vite favicon | P3 |
| `frontend/src/features/public/components/PrivacyPolicyPage.tsx:38-84 (8 lines)` | bookings, consent forms, health data, body maps, tattoo history, studios | P4 |
| `frontend/src/features/public/components/TermsOfServicePage.tsx:33-41` | "booking, deposit, consent-form, and studio-management tooling for tattoo studios", §3 Bookings | P4 |
| `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs:43-164, Templates/StudioRegisteredAdmin.html` | artist-invite, studio-join and studio-registered emails (never sent: no caller) | P5 delete |
| `SynthCrate.Infrastructure/Services/PlanLimitService.cs:68,191` | "This studio's plan allows up to N … Upgrade the plan to continue." (`appointments per month`) | **Left, flagged:** reachable only through the dormant plan model (the dormant studio's plan and its studio-prefix storage count); §2 says do not touch `PlanLimitService` |

**Dormant-only (rendered or sent only when a feature switch is on: the billing/referral admin pages, routed
only behind `FEATURES.billing`/`FEATURES.referrals`, including `AdminDashboardPage`'s `BillingDashboard` branch; the
billing/referral admin endpoints, mapped only behind `Features:Billing`/`Features:Referrals`; billing jobs scheduled
only by billing code; POK payment messages).** Out of scope (§2, dormant modules); counted by file:

- `SynthCrate.Infrastructure/Services/PokPaymentProvider.cs`: 53
- `frontend/src/features/platform/components/SubscriptionOversightPage.tsx`: 34
- `SynthCrate.Infrastructure/Services/Pok/PokAuthClient.cs`: 33
- `frontend/src/features/platform/components/AdminDashboardPage.tsx`: 32
- `frontend/src/features/platform/components/PlatformReferralPage.tsx`: 25
- `SynthCrate.Application/Platform/Commands/AdminGenerateReferralCodeCommand.cs`: 21
- `SynthCrate.Application/Platform/Commands/ExtendTrialCommand.cs`: 21
- `frontend/src/features/platform/components/CashActivationForm.tsx`: 21
- `SynthCrate.Infrastructure/Jobs/TrialExpiryWarningJob.cs`: 17
- `SynthCrate.Infrastructure/Jobs/PastDueReminderJob.cs`: 16
- `SynthCrate.Application/Platform/Commands/CancelSubscriptionCommand.cs`: 13
- `frontend/src/features/platform/components/ExtendTrialReview.tsx`: 12
- `frontend/src/features/platform/components/CancelSubscriptionReview.tsx`: 11
- `frontend/src/features/platform/components/receipts.ts`: 7
- `SynthCrate.Application/Platform/Queries/GetAdminCancellationQuoteQuery.cs`: 5
- `frontend/src/features/platform/components/DataMaintenanceCard.tsx`: 5
- `frontend/src/features/platform/components/RefundInvestigation.tsx`: 5
- `frontend/src/features/platform/components/ConsequenceReview.tsx`: 4
- `frontend/src/features/platform/components/subscriptionKnowledge.ts`: 4
- `frontend/src/features/platform/components/subscriptionConsequences.ts`: 2
- `frontend/src/features/platform/components/ActionReceipt.tsx`: 1

**Internal (677 hits):** identifiers (`StudioId`, `studioName`, `maxAppointmentsPerMonth`,
`AppointmentCreated`, `useStudioCurrency`, config keys such as `BodyMaps`, `CardDepositsEnabled`), code comments, and
Serilog templates. Not shown to users. Counted by file in `s5-audit-before.txt` order; the top ten:

- `SynthCrate.Infrastructure/Services/PlanLimitService.cs`: 32
- `frontend/src/features/public/components/RefundPolicyPage.tsx`: 31
- `frontend/src/features/platform/platform.types.ts`: 29
- `frontend/src/features/platform/platformApi.ts`: 28
- `SynthCrate.Application/Platform/Revenue/MrrInputLoader.cs`: 25
- `SynthCrate.API/Endpoints/PlatformEndpoints.cs`: 24
- `SynthCrate.Application/Platform/Queries/GetPlatformStatsQuery.cs`: 24
- `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs`: 19
- `SynthCrate.Infrastructure/Persistence/Seed/StripeDemoSeeder.cs`: 18
- `SynthCrate.Infrastructure/Services/ReferralRewardService.cs`: 15

**Also found by reading, outside the grep's words:** the same account menu in `PublicPageHeader.tsx` links
"Saved" to `/saved`, a page the browse run deleted (UX5), and `DeleteAccountPage` still says saved images are
deleted. Both are fixed in P2 with the tattoo hits and listed there.

## P1: Unpublish the tattoo-era marketing pages — done

- **Deleted:** `FeaturesPage.tsx`, `FaqPage.tsx`, their exports in `features/public/index.ts`, and their tests
  `FeaturesPage.test.tsx` (4) and `FaqPage.test.tsx` (5). **`MarketingCtaRow.tsx` kept:** `PricingPage` still imports it
  (the prompt deletes it only "if no other importer"); it renders only on `/pricing`, so only with Billing on.
- **Router:** `/features` and `/faq` → `<Navigate to="/" replace />`; `/pricing` and `/refund-policy` render their pages
  only when `FEATURES.billing` is on, otherwise `<Navigate to="/" replace />`.
- **nginx (open decision 3):** `location = /features` and `location = /faq` answer `301 /`, placed before the SPA
  fallback, with `absolute_redirect off` so the `Location` is the relative `/` (by default nginx wrote
  `http://localhost:8080/`, the container's internal port, which would be wrong behind any proxy). Verified locally in
  the Dockerfile's runtime image (`nginxinc/nginx-unprivileged:1.27-alpine`, template mounted): `nginx -t` passes,
  `/features` and `/faq` answer `301` with `Location: /`, other routes unchanged. The redirect stayed (no fallback to
  SPA-only needed).
- **CI smoke test (`.github/workflows/ci.yml`), updated:** it asserted `/pricing`'s prerendered title and canonical,
  which no longer exist with Billing off; `/contact` stands in. It now also asserts the 301s. Its home-page title
  check still expected the tattoo tagline ("booking &amp; studio management"), stale since the public-catalog run
  changed `index.html` (UX2): it now expects "charts and new music made with AI". **Flag:** CI is not run locally;
  the image build and smoke step are verified only as far as the local nginx check above.
- **Footer:** the Refund Policy link renders only when `FEATURES.billing` is on.
- **`siteRoutes.ts`:** `/features` and `/faq` removed from `ROUTE_META`. `/pricing` and `/refund-policy` keep their
  entries (their dormant pages read them) but a new `BILLING_ONLY_ROUTES` set keeps them out of `STATIC_ROUTES` unless
  `VITE_FEATURES_BILLING=true` (read like `SITE_URL`, since the file cannot import `features.ts`), so
  `prerender-meta.ts` writes neither. Their two descriptions still describe studios: dormant text, rewritten with
  monetization.
- **Backend:** `SitemapPaths.Marketing` = `"/", "/discover", "/contact"`, with a comment that turning Billing on must
  re-add `"/pricing"`. The frontend drift test compares against the billing-off route set and says the same.
- **In-app links to the removed pages:** none left in a live screen. The only remaining one is `MarketingCtaRow`'s
  `/pricing` link, rendered only on the dormant `/pricing` page.
- **Tests:** `router.test.tsx` (`/features`, `/faq`, `/pricing`, `/refund-policy` go home with Billing off; the old
  refund-policy render case became the contact case); new `router.billing.test.tsx` (Billing mocked on: `/pricing`
  and `/refund-policy` render, `/features` still goes home); `SiteFooter.test.tsx` (no Refund Policy link with Billing
  off); `siteRoutes.test.ts` (route set less the billing-only pages, nothing deleted listed); `prerenderMeta.test.ts`
  (no `features/faq/pricing/refund-policy.html`); `RouteMetaConsistency.test.tsx` (deleted pages dropped, canonical
  case on `/contact`); new integration test `ThePagesShard_ListsExactlyTheHomePageDiscoverAndContact`
  (`/sitemaps/pages-1.xml`). `PublicContentPages.test.tsx` needed no change (it never covered Features or FAQ; the
  Refund Policy component and its test stay). Playwright: the "every SPA page" test visits `/contact` and `/terms`
  instead of `/features` and `/faq`.
- **Verified:** build 0/0, format clean, unit 1,805, SEO integration tests 7/7, lint 0 errors, vitest 1,405 in 137
  files, `accessibility.spec.ts` 34/34.
- **Help:** No Help change: no article or manual section links to the unpublished pages. No tour change.

## P2: Neutral copy on live screens — done

**Replaced (exact strings from the prompt):**

| File | Before | After |
|---|---|---|
| `LoginPage.tsx` | "Run your studio. Book clients. Manage your team." | "Charts and new music made with AI." |
| `ClientRegisterPage.tsx` | "Create a client account to book appointments." | "Create a free listener account." |
| same (`CardDescription`) | "Free client account — book, track, and manage your appointments." | "Your plays count toward the charts while you're signed in." |
| `NotFoundPage.tsx` | "Discover studios"; home button `bg-violet-600 hover:bg-violet-700 text-white` | "Browse music"; home button uses the default `Button` variant (tokens only). Its props comment "public studio directory" → "public catalog" |
| `ReadOnlyBanner.tsx` | studio-subscription line (creator) and "book or change an appointment … contact the studio" (listener) | both "Changes can't be saved right now. Please try again later." (comment rewritten) |
| `PlanLimitBanner.tsx` | "Ask the studio owner to upgrade the plan." | "This account has reached a plan limit." |
| `baseQuery.ts` fallbacks | "Your studio is in read-only mode." / "This studio's plan limit was reached." | "This account is in read-only mode." / "This account's plan limit was reached." |
| `HelpInsightsPage.tsx` | "What studio users searched for…" | "What users searched for…" |
| `PlanManagementPage.tsx` | "N studio(s) subscribed" (title, aria-label, delete warning); "Create your first plan to allow studios to subscribe." | "N subscriber(s)" (aria-label "N subscriber(s) on {plan}"); "Create your first plan." |
| `public/manifest.json` `description` | "Appointment booking and studio management for tattoo studios." | `SITE_META_DESCRIPTION` |

**Plans admin (labels only):** the list line no longer shows the artists and appointments limits (only storage), and
the edit form no longer renders the Artists, Appointments/mo and Locations inputs (nor the Locations "not enforced"
note). Their values stay in the form's values, loaded from the plan, and go back unchanged on save (test below), so
`Plan`, its columns and `PlanLimitService` are untouched. **Recorded:** the plan model needs redesign with
monetization; its artists/appointments/locations limits belong to the tattoo product and nothing in the music
product reads them.

**Visible hits not in the prompt, fixed by the same rules:**
- `PublicPageHeader.tsx`: the signed-in account menu's "Book appointment" (→ `/book`) and, beside it, "Saved"
  (→ `/saved`): neither route exists (the first went with the tattoo domain, the second with UX5's saved images).
  Both items removed. (The "Saved" item was a browse-run miss: its inventory grep did not match `/saved`.)
- `DeleteAccountPage.tsx`: "your saved images, tour progress and notifications are deleted" → "your tour progress and
  notifications are deleted" (saved images no longer exist; the Help article was already fixed by the browse run).

**Left, flagged:** `PlanLimitService`'s server message ("This studio's plan allows up to N … Upgrade the plan to
continue.") reaches the banner only through the dormant plan model: the presigned-upload query is quota-checked
against the dormant studio's plan (Free: 1 GB) and that studio's `StorageUsageBytes`, which only the studio-prefix
storage reconciliation sets. §2 forbids touching `PlanLimitService`; when it does fire, the banner adds "This account
has reached a plan limit." after it. Also noticed, not tattoo text: the sign-in and listener sign-up cards still show
the pen icon (`PenLine`) beside the wordmark, which UX6 replaced only in the header (design follow-up).

**Tests:** `LoginPage.test.tsx` (new subtitle, hero-section lookups, new "no tattoo wording" case);
`ClientRegisterPage.test.tsx` (new case: both strings, no `/tattoo|studio|appointment|booking/i`); `router.test.tsx`
(404: "Browse music", no tattoo wording; owner case); `ReadOnlyBanner.test.tsx` (creator and listener cases rewritten
for the neutral sentence, no tattoo wording); `PlanLimitBanner.test.tsx`; `ArtistLayout.test.tsx` and
`ClientLayout.test.tsx` (banner text); `HelpInsightsPage.test.tsx` (new case); `PlanManagementPage.test.tsx`
(subscriber strings); `PlanEditPage.test.tsx` (fixture now has appointments 15 and locations 2; new case: the three
fields are absent and a save sends 5/15/2 back; the Unlimited case uses Notifications/mo, now the first field);
`PublicPageHeader.test.tsx` (no "Book appointment" or "Saved" item); `DeleteAccountPage.test.tsx`; new
`scripts/__tests__/manifest.test.ts` (description equals `SITE_META_DESCRIPTION`, no tattoo wording).

**Help:** No Help change: `sign-up-listener` (rewritten by the browse run) and `admin-plans` ("the plans on offer and
their limits") neither quote a replaced string nor name a hidden limit, in `helpContent.ts` or the manual. Tour:
`admin-plans-nav` unchanged, as the prompt says.
**Verified:** `tsc -b` clean, lint 0 errors (7 warnings, unchanged), vitest 1,411 in 138 files, Playwright
`accessibility`, `critical-path` and `mobile-header` specs 96/96 (both schemes). No backend change in P2.

## P3: Brand assets (placeholders) — done

- `generate-og-image.mjs`: `TAGLINE` = "Charts and new music made with AI" (the `SITE_TAGLINE` text after "SynthCrate — ",
  sentence-cased), `SUBLINE` = "Weekly charts · New tracks · How every track was made"; the "PLACEHOLDER brand asset"
  comment kept. Run; `og-image.png` regenerated: 1200×630, 104 KB (was the TattooOS image).
- New `scripts/generate-app-icons.mjs` (Playwright Chromium, no new dependency, run manually): a Bodoni Moda 700 "S" in
  `#863BFF` on `#19161D`, written to `public/icons/icon-192.png` (4 KB) and `icon-512.png` (11 KB). **Deviation:** the
  prompt says to load the font through a `file://` URL; Chromium refuses a `file://` font from the `about:blank` page
  `setContent` renders, so the script embeds `public/fonts/bodoni-moda-700.woff2` as a `data:` URL instead (still
  local, nothing fetched), and it refuses to write an icon if the font did not load, rather than silently using a
  fallback serif. Both icons were looked at after generation.
- `favicon.svg`: hand-written rounded square in `#863BFF` with a white serif "S" (`'Bodoni Moda', Didot, Georgia,
  serif`, 700), replacing Vite's logo.
- `manifest.json` `theme_color` (`#7c3aed`) left as is: not tattoo-related; **design follow-up** (it is not the After
  Hours primary).
- **Tests:** new `scripts/__tests__/brandAssets.test.ts`: og-image 1200×630 and under 300 KB; icons 192 and 512 (read
  from the PNG header); favicon contains `>S<` and no `<path`; no text file in `frontend/public` names TattooOS.
- `git grep`/`grep -r -i tattooos frontend/public`: nothing left.
- **Help:** No Help change: no article shows or describes these images. No tour change.
