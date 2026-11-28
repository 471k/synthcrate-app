# Run report: tattoo remnant removal (UX9), 2026-11-28

Prompt: `docs/claude/overnight-prompt-tattoo-remnant-removal-2026-11-28.md`. Branch `chore/tattoo-remnant-removal` from
`main` at `38da029` (stage 5 of `overnight-runbook-2026-11-28.md`). Not pushed; no PR.

## Progress

- [x] P1 Unpublish the tattoo-era marketing pages
- [x] P2 Neutral copy on live screens
- [x] P3 Brand assets (placeholders)
- [x] P4 Legal pages: remove tattoo-specific statements
- [x] P5 Dead tattoo-era email code
- [x] P6 Close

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

## P4: Legal pages: remove tattoo-specific statements, keep the structure — done

Removal only: no sentence was added except the "[Pending legal review…]" markers the prompt prescribes. Where a
sentence mixed tattoo and non-tattoo items, the whole sentence was removed (trimming it would have meant writing new
legal text). `LawyerReviewBanner` and `HAS_FINAL_LEGAL_COPY` are untouched; both pages still show the banner.

### For Legal

**Privacy Policy (`/privacy`, `PrivacyPolicyPage.tsx`)**

| Section | Before (removed verbatim) | After |
|---|---|---|
| 1. Personal data we collect | "Account and contact details (name, email, phone), booking and appointment records, uploaded designs and portfolio images, and signed consent records." | removed |
| 1 | "**Special-category (health) data.** If you complete a client profile, we may process medical notes and allergies you provide. This is special-category data under Art. 9 GDPR / Law 124/2024. It is used only by the studio you provide it to and is **not** shared with other studios." | removed |
| 1 | "**Portable profile (optional).** You may opt in to share your tattoo history — body-map locations, tattoo photos, and descriptions — with other studios on SynthCrate, via a separate, explicit consent you can withdraw at any time. This sharing never includes your medical notes, allergies, contact details, or payment history." | removed |
| 1 | "**Instagram (optional).** If an artist connects an Instagram Business or Creator account, we receive the account's username and recent photo posts through Instagram's official API, and store an encrypted access token. We use them only to show those photos on the artist's public portfolio and to display a Verified badge; we never post on the artist's behalf. Disconnecting in SynthCrate, or removing SynthCrate under Instagram Settings → Apps and websites, stops all access and deletes the stored token and the synced photos: in SynthCrate immediately, and on Instagram's side as soon as Instagram notifies us of the removal. If you want your Instagram data deleted another way, contact us via the Contact page." (Instagram has no provider in SynthCrate; the photos fed the deleted portfolio.) | removed |
| 1 (now empty) | | **"[Pending legal review.]"** |
| 2. Purposes and legal basis | "Performance of a contract (managing your bookings, deposits and consent records); legitimate interests (securing the service, fraud prevention); consent (special-category health data, optional cross-studio profile sharing, marketing where applicable); and legal obligation (tax/accounting records)." (one sentence; it mixed tattoo and general bases) | removed |
| 2 (now empty) | | **"[Pending legal review.]"** |
| 3. Data retention | "Consent forms and body-map data are retained for 7 years after your last appointment or account closure — the standard body-art record-retention period — then soft-deleted and, after a 30-day grace window, permanently purged." | removed; the first sentence ("We keep records only as long as necessary for the purposes above and applicable law.") stays word for word |
| 4. Sub-processors | "Twilio — SMS notifications" (SMS existed for booking reminders and confirmations; `SendSmsAsync` has no caller in SynthCrate) | row removed |
| 4 | "Meta (Instagram) — optional account connection and Verified badge for artists" (no Instagram provider exists; see §1) | row removed |
| 4 | "Payment provider (POK) — *planned, not yet live;* listed here for transparency ahead of launch" (POK was the deposit provider for bookings; its code is dormant) | row removed |
| 4 | Cloudflare R2, Resend, hosting provider rows and the "Contact form" paragraph | unchanged |
| 5. Your rights, 6. Controller and contact | | unchanged, word for word |

**Terms of Service (`/terms`, `TermsOfServicePage.tsx`)**

| Section | Before (removed verbatim) | After |
|---|---|---|
| 1. The service | "SynthCrate provides booking, deposit, consent-form, and studio-management tooling for tattoo studios and their clients." | **"[Pending legal review: a description of the SynthCrate music catalog service.]"** |
| 3. Bookings, deposits and payments (whole section) | "Deposits, cancellations, no-shows and refunds are governed by each studio's configured policy, summarised on our Refund Policy page." | section removed; "4. Acceptable use" → "3.", "5. Liability and changes" → "4." |
| 2. Accounts and eligibility, Acceptable use, Liability and changes | | unchanged, word for word ("other tenants' data" in Acceptable use is generic and was left) |

**Not described anywhere yet:** the music product's real processing: accounts (name, email, password, OAuth sign-in),
creator profiles and linked social accounts, uploaded audio and artwork, AI provenance declarations, AI-detection
scans (audio sent to the SH Labs vendor, which is **not** in the sub-processor list; see the AI detection run's AD7
launch blocker), play events for the charts, traffic analytics (hashed/truncated IPs), moderation reports and
appeals, feedback and support threads. The Refund Policy page (dormant, now unrouted with Billing off) still
describes tattoo deposits; it was out of P4's scope and stays as written until Billing returns.

### Tests and Help

- `PublicContentPages.test.tsx`: the old "names special-category health data and the planned payment sub-processors"
  case asserted the removed text; replaced by two cases: each page's headings in their new numbering, the banner
  still rendered, the pending markers, no Twilio/POK/Instagram row, and no
  `/tattoo|studio|booking|deposit|consent form|body.?map|appointment/i` in the page.
- Axe for `/privacy` and `/terms` (both schemes) runs in the Playwright "every SPA page" test (P6 full run).
- **Help:** `git grep -i -E "privacy|terms"` in Help and the manual: no article links to or quotes either page (only the
  keyword "privacy" on `account-delete`). No Help change. No tour change.

## P5: Dead tattoo-era email code — done

- Re-confirmed with `git grep -n -E "RenderArtistInvite|RenderStudioJoinInvite|RenderStudioRegisteredAdmin"`: no caller
  outside `EmailRenderer.cs`, `IEmailRenderer.cs` and one test (none in a dormant module).
- **Deleted:** `RenderArtistInvite`, `RenderStudioJoinInvite`, `RenderStudioRegisteredAdmin` and their interface members;
  `Templates/StudioRegisteredAdmin.html`; the `_studioRegisteredAdminTemplate` field and `LoadEmbeddedTemplate` helper
  (nothing else used them) with their now-unused `System.Globalization`/`System.Reflection` usings. The csproj is
  untouched: its `<EmbeddedResource Include="Services\MailKit\Templates\*.html" />` now matches nothing, and the build
  is clean.
- **Test:** `NotificationServiceEmailTests.SendEmailAsync_SendsAPlainTextPartWithTheLinksKept` used `RenderArtistInvite`
  only as sample HTML for the plain-text conversion; it now uses `RenderEmailVerification` (same assertions: heading
  first, link kept in parentheses, no tags or `&amp;`, title not repeated). Kept rather than deleted so the conversion
  keeps its test. The remaining renderer tests are unchanged and green.
- **Flag:** `MailKit/TemplateRenderer.cs` (a generic `{{var}}` renderer) has no caller now that the only templated email
  is gone. It is not tattoo text and the prompt does not list it, so it stays; delete it in a later cleanup if no
  templated email is planned.
- **Verified:** build 0/0, format clean, unit 1,805.
- **Help:** No Help change: these emails were never sent. No tour change.

## P6: Close — done

### Counts against the baseline (§0.2)

| Suite | Baseline (`38da029`) | Now | Why it moved |
|---|---|---|---|
| Release build | 0 errors, 0 warnings | 0 errors, 0 warnings | |
| `dotnet format --verify-no-changes` | clean | clean | |
| Unit | 1,805 | 1,805 | the plain-text email test was repointed, not removed |
| Integration (Docker MySQL) | 333 | 334 | +1: `ThePagesShard_ListsExactlyTheHomePageDiscoverAndContact` |
| Frontend `tsc -b` | clean | clean | |
| Frontend lint | 0 errors, 7 warnings | 0 errors, 7 warnings | unchanged |
| Vitest | 1,408 in 138 files | 1,417 in 139 files | −9 with the deleted `FeaturesPage.test.tsx` (4) and `FaqPage.test.tsx` (5); +3 files (`router.billing.test.tsx`, `scripts/__tests__/manifest.test.ts`, `scripts/__tests__/brandAssets.test.ts`) and new cases in the router, footer, siteRoutes, prerender, login, register, help-insights, plan-edit, header and legal-page tests; the old Privacy test was replaced by two |
| Playwright (both colour-scheme projects) | 172 | 172 passed (10.6 min) | unchanged count: the "every SPA page" test visits `/contact` and `/terms` instead of `/features` and `/faq` |

### §0.3 audit after (re-run on the final branch)

The audit command now returns **1003 hits** (was 1,076). **Visible with every feature switch off: none.**
Every remaining hit is one of:

- **Internal (613):** identifiers, code comments (including this run's own `UX9` notes) and
  Serilog templates. Top files: `SynthCrate.Infrastructure/Services/PlanLimitService.cs` (35), `frontend/src/features/platform/platform.types.ts` (29), `frontend/src/features/platform/platformApi.ts` (28), `SynthCrate.Application/Platform/Revenue/MrrInputLoader.cs` (25), `SynthCrate.API/Endpoints/PlatformEndpoints.cs` (24), `SynthCrate.Application/Platform/Queries/GetPlatformStatsQuery.cs` (24), `SynthCrate.Infrastructure/Services/ReferralRewardService.cs` (21), `SynthCrate.Infrastructure/Persistence/Seed/StripeDemoSeeder.cs` (19).
- **Dormant-only (388):** rendered or sent only with a feature switch on: the Billing/Referral
  admin pages and endpoints (as before), and now also `PricingPage.tsx`, `RefundPolicyPage.tsx`, `MarketingCtaRow.tsx`,
  `planHighlights.ts` and the `/pricing`/`/refund-policy` descriptions in `siteRoutes.ts` (routed only with Billing on),
  and `UpdatePlanCommand`'s subscriber message (only with Billing's subscription rows). By file:
  `SynthCrate.Infrastructure/Services/PokPaymentProvider.cs` (53);
  `frontend/src/features/platform/components/SubscriptionOversightPage.tsx` (34);
  `SynthCrate.Infrastructure/Services/Pok/PokAuthClient.cs` (33);
  `frontend/src/features/public/components/RefundPolicyPage.tsx` (33);
  `frontend/src/features/platform/components/AdminDashboardPage.tsx` (32);
  `frontend/src/features/platform/components/PlatformReferralPage.tsx` (25);
  `SynthCrate.Application/Platform/Commands/AdminGenerateReferralCodeCommand.cs` (21);
  `SynthCrate.Application/Platform/Commands/ExtendTrialCommand.cs` (21);
  `frontend/src/features/platform/components/CashActivationForm.tsx` (21);
  `SynthCrate.Infrastructure/Jobs/TrialExpiryWarningJob.cs` (17);
  `SynthCrate.Infrastructure/Jobs/PastDueReminderJob.cs` (16);
  `SynthCrate.Application/Platform/Commands/CancelSubscriptionCommand.cs` (13);
  `frontend/src/features/platform/components/ExtendTrialReview.tsx` (12);
  `frontend/src/features/platform/components/CancelSubscriptionReview.tsx` (11);
  `frontend/src/features/platform/components/receipts.ts` (7);
  `SynthCrate.Application/Plans/Commands/UpdatePlanCommand.cs` (5);
  `SynthCrate.Application/Platform/Queries/GetAdminCancellationQuoteQuery.cs` (5);
  `frontend/src/features/platform/components/DataMaintenanceCard.tsx` (5);
  `frontend/src/features/platform/components/RefundInvestigation.tsx` (5);
  `frontend/src/features/platform/components/ConsequenceReview.tsx` (4);
  `frontend/src/features/platform/components/subscriptionKnowledge.ts` (4);
  `frontend/src/features/public/planHighlights.ts` (3);
  `frontend/src/features/platform/components/subscriptionConsequences.ts` (2);
  `frontend/src/features/public/components/PricingPage.tsx` (2);
  `frontend/src/shared/seo/siteRoutes.ts` (2);
  `frontend/src/features/platform/components/ActionReceipt.tsx` (1);
  `frontend/src/features/public/components/MarketingCtaRow.tsx` (1);
- **Flagged, left by rule:** `SynthCrate.Infrastructure/Services/PlanLimitService.cs:68`, `SynthCrate.Infrastructure/Services/PlanLimitService.cs:191`: `PlanLimitService`'s message (P2), reachable only through the dormant
  plan model; §2 forbids touching the service.

### Built output (`corepack pnpm build`, then `grep -r -i -l -E "tattoo|booking|consent form|appointment" dist`)

- The build prerendered exactly `discover.html`, `contact.html`, `privacy.html` and `terms.html` (no `pricing`,
  `refund-policy`, `features` or `faq`). None of the HTML files matches.
- `dist/assets/index-*.js` (the single app chunk) matches, from dormant code that ships in the bundle: the `/pricing`
  `ROUTE_META` description, `PricingPage` copy and `planHighlights` ("Up to N appointments per month"), the Billing
  page's usage card ("Appointments this month", upgrade line), the promo-code forms ("discount on their deposit at
  booking"), the Refund Policy text, and the plan form's field names (`maxAppointmentsPerMonth`). None renders with the
  switches off. Expected while dormant code ships in the bundle.
- `dist/sw.js` matches in a code comment only.

### Docs

- `architecture.md`: Module Map "Public catalog" row (deleted pages, billing-gated `/pricing`/`/refund-policy`, the
  sitemap's pages shard) and "Billing (dormant)" row (its public pages). AllowAnonymous rows unaffected (no endpoint
  added or removed). No Decisions Log row: UX9 is already recorded and every choice here was dictated or is recorded
  in this report.
- `frontend.md`: "Public pages of a dormant module" bullet under Feature switches; new "Placeholder brand assets"
  section (both scripts, the favicon, the test); the breakpoint note no longer names the deleted features page.
- `seo.md`: the `pages` shard list and the prerender's route set.
- `copy-placeholders-2026-11-28.md`: rows 15–21 (listed by the consultation) shipped with this run; added rows 24
  (admin Plans and Help insights labels) and 25 (the legal pending markers, Legal's); §2 now has a "What happened"
  column for every tattoo-era page.
- `ui-reference-2026-11-28.md` §1: untouched (its rows are dated snapshots; none is made wrong by this run).

### Open decisions (as written in the prompt)

1. **Legal pages:** removal only; "For Legal" (P4) lists every removed sentence verbatim with before/after, the
   sections now pending, and what the music product's processing is that no page describes yet (including the SH Labs
   AI-detection vendor missing from the sub-processor list).
2. **Placeholder strings:** the prompt's exact strings were used and are all in `copy-placeholders-2026-11-28.md`.
3. **Redirect status:** nginx 301 for `/features` and `/faq` plus the SPA `<Navigate replace>`. The template passes
   `nginx -t` in the runtime image and the 301s were checked with curl; `absolute_redirect off` added so the Location
   is relative. CI's smoke test updated (see P1); not run in CI from here.

### Other flagged items

- `PlanLimitService` message (P2); `TemplateRenderer` now unused (P5); the plan model's artists/appointments/locations
  limits need redesign with monetization (P2); `manifest.json` `theme_color` and the sign-in/sign-up pen icon are design
  follow-ups (P2, P3); the CI smoke test's home-title check had been stale since UX2 (P1); the browse run's missed
  "Saved" menu item and the delete-account sentence were fixed here (P2).

### Final self-check

- [x] Clean Release build, no new warning codes; all suites green; counts explained (table above).
- [x] `git diff --stat main -- '*.csproj' package.json frontend/package.json pnpm-lock.yaml frontend/pnpm-lock.yaml` empty.
- [x] §0.3 audit: zero visible hits outside the excluded paths (classified above).
- [x] `/features`, `/faq` → 301 (nginx, checked in the runtime image) and SPA redirect; `/pricing`, `/refund-policy`
  unreachable with Billing off (router test; footer link hidden); sitemap pages shard = `/`, `/discover`, `/contact`
  (integration test).
- [x] `og-image.png`, icons and favicon regenerated; no "TattooOS" or "T" icon left in `frontend/public` (test + look).
- [x] Legal pages: banner present (tests); "For Legal" complete (P4).
- [x] No change inside dormant module folders, the `Plan` entity, `PlanLimitService` or migrations (`git diff --name-only
  main` over those paths is empty).
- [x] No PII in logs (no log line added or changed). Axe clean on every page touched, light and dark (the Playwright run:
  `/login`, `/register`, `/contact`, `/terms`, `/privacy`, `/no-such-page` and the rest).

### Local verify commands

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test
pnpm exec vite --port 5199 --strictPort &   # 5173 is taken on this machine
PLAYWRIGHT_BASE_URL=http://localhost:5199 pnpm exec playwright test
pnpm build && ls dist/*.html                 # discover, contact, privacy, terms only
node scripts/generate-og-image.mjs && node scripts/generate-app-icons.mjs   # only to regenerate the placeholders
```
