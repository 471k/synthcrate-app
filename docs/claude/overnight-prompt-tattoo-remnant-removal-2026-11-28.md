# Overnight master prompt: remove every user-visible tattoo-studio remnant (2026-11-28)

**Requester:** Phi · **Origin:** Engineering Consultation chat 2026-11-28 ("make sure nothing is related to tattoo
studio"), decision **UX9** (Decisions Log, `docs/claude/architecture.md`) · **Mode:** fully autonomous, no user present.
Take the most reasonable reading, record it in the run report, never stop to ask, except where a rule below says STOP.
**Assumed tenancy model:** global catalog + ownership guards (2026-11-24). **Soft delete:** non-tenant `DeletedAt`
filter (2026-11-27). **Visibility:** `CatalogVisibility` + D11b. **Dormant code:** kept, not deleted (2026-11-24). Do
not change any of them.
**Runs last.** It depends on `overnight-prompt-public-catalog-ux-2026-11-28.md` (UX1–UX3) **and**
`overnight-prompt-browse-and-template-removal-2026-11-28.md` (UX4–UX7) being merged into `main`; those runs already
remove the tattoo copy on `/`, the header, the tagline and meta description, `/discover`, the portfolio and reviews.
Section 0.1 checks this and stops otherwise. It does not depend on the AI-detection prompt.
**Verified against live source** on `main` HEAD `9e93329` (2026-11-28), before those runs. Line numbers are from that
checkout; re-find by content. Files the earlier runs rewrite are not edited here except where named.

**Scope (UX9).** Everything a visitor, a signed-in user, an admin, a search engine or a link preview can see.
**Out of scope:** code inside dormant module folders (`features/billing`, `features/promo-codes`, the Billing,
Payments, PromoCodes, Referrals and Studios backend modules), internal identifiers (`Studio`, `StudioId`,
`studioName` fields, notification type names such as `AppointmentCreated`), code comments, tests, migrations, docs.
Users never see these, and the dormant-code decision keeps them for monetization.

**Phases.** P1 unpublish tattoo-era pages · P2 neutral copy on live screens · P3 brand assets · P4 legal placeholders ·
P5 dead tattoo-era email code · P6 close.

---

## 0. Before anything

### 0.1 Git: gate, checkpoint, branch or resume
```bash
git status --short
git add -A && git commit -m "chore: checkpoint before tattoo remnant removal"   # only if status was non-empty
git checkout main
git cat-file -e main:frontend/src/features/public/components/PublicCreatorPage.tsx \
  && git cat-file -e main:frontend/src/shared/components/AppThemeScope.tsx \
  && ! git cat-file -e main:frontend/src/features/public/components/PortfolioFeed.tsx 2>/dev/null \
  || { echo "ABORT: the public-catalog UX run and the browse/template-removal run must both be on main"; exit 1; }
git branch --list chore/tattoo-remnant-removal | grep -q . && git checkout chore/tattoo-remnant-removal || git checkout -b chore/tattoo-remnant-removal
```
- On abort: write the reason to `docs/claude/run-report-tattoo-remnant-removal-2026-11-28.md`, commit it, STOP.
- Resume from the run report's first unchecked phase if the branch exists. Never recreate it.
- Checkpoint containing anything outside `docs/` and `AGENTS.md`: list it and STOP.
- Do not push. Do not open a PR.

### 0.2 Baseline
Build, unit, integration, `tsc -b`, lint, vitest, Playwright (both colour schemes). Use the browse run's final counts
as the expected baseline; record yours. Anything red: record and STOP.

### 0.3 The audit list (record it in the run report before changing anything)
```bash
git grep -n -i -E "tattoo|studio|booking|deposit|consent form|appointment|body ?map|aftercare|walk-in|waitlist|TattooOS" -- \
  frontend/src frontend/public frontend/index.html frontend/scripts SynthCrate.API SynthCrate.Application SynthCrate.Infrastructure \
  ':!**/__tests__/**' ':!**/*.test.*' ':!**/Migrations/**' \
  ':!frontend/src/features/billing/**' ':!frontend/src/features/promo-codes/**' \
  ':!SynthCrate.Application/Billing/**' ':!SynthCrate.Application/Payments/**' ':!SynthCrate.Application/PromoCodes/**' \
  ':!SynthCrate.Application/Referrals/**' ':!SynthCrate.Application/Studios/**'
```
Classify every hit as **visible** (rendered text, `aria-label`, `alt`, `title`, meta tag, manifest, image, email
body, API message shown to a user) or **internal** (identifier, comment, type name, log text). Every visible hit must be
gone by P6; each phase below names the ones known on 2026-11-28. A visible hit not listed here: fix it by the same
rules (neutral wording, no marketing copy) and list it.

---

## 1. Decisions already made / open decisions

| Decision | Source |
|---|---|
| UX9: no user-visible tattoo-studio content; scope and exclusions as above | Decisions Log 2026-11-28 |
| UX8: copy is Marketing's, policy text Legal's; engineering ships neutral placeholders listed in `copy-placeholders-2026-11-28.md` | Decisions Log 2026-11-28 |
| Plans admin page stays routed (extraction P4.3, `AdminLayout.tsx` comment "Plans is always on") | Extraction 2026-11-26 |
| Monetization model and plan limits: do not build blind | Project rule |
| Dormant modules kept, not deleted | Decisions Log 2026-11-24 |

**Open, decide as written and flag:**
1. *Legal pages.* P4 removes statements, it never writes new legal commitments. Every removed sentence and every
   section marked "[Pending legal review]" goes into the run report under "For Legal", verbatim, with before/after.
2. *Placeholder strings.* Use exactly the strings in this prompt. Add each to `copy-placeholders-2026-11-28.md`.
3. *Redirect status.* Unpublished pages redirect with HTTP 301 from nginx and with a client-side `<Navigate replace>`
   in the SPA. If editing `frontend/nginx.conf.template` breaks its existing tests or the container build, keep the
   SPA redirect only and flag it.

---

## 2. Do not touch (with reasons)

- Dormant module folders and their routes, nav entries and tour steps (already behind `FEATURES.*`): kept for
  monetization; their tattoo-era wording is rewritten when monetization is designed.
- Internal identifiers, DTO field names, database columns, notification type names: renaming them is churn with no
  user benefit and touches dormant contracts.
- `Plan` entity and its limit columns (`MaxArtists`, `MaxAppointmentsPerMonth`, `MaxLocations`, …), `PlanLimitService`,
  the seeded Free plan, plan endpoints: monetization model, do not build blind. P2 changes only labels and which fields
  the admin UI shows.
- `LawyerReviewBanner` and `HAS_FINAL_LEGAL_COPY`: stay as they are; the banner keeps saying the text is not final.
- Everything the two earlier runs own (`HomePage`, `PublicPageHeader`, `legalEntity.ts`, `index.html` title/description,
  `DiscoverPage`, `PublicCreatorPage`): already neutral; edit only to fix a hit P0.3 still finds there.
- `.claude/skills/run-synthcrate-app/SKILL.md` ("TattooOS" names an unrelated local app on port 5173): developer note.
- Packages: **no new npm or NuGet package.** P3 uses the Playwright Chromium the repo already has.

---

## 3. Constraints (restated every time)

No new packages without flagging (none needed). No `useEffect` for data fetching; this run adds none. TypeScript
strict, no `any`. Explicit C# types per `conventions.md`. MediatR + FluentValidation, no logic in endpoints. Every
endpoint `.RequireAuthorization()` with the right policy or `.AllowAnonymous()` + rate limit with its AllowAnonymous
row (this run adds no endpoint). Ownership per the recorded tenancy decision. Never log PII; Serilog structured logs
only. Tests ship with every change; deleted code takes its tests, listed in the run report. Tailwind only, semantic
tokens (replace any `violet-*` palette class you touch with tokens), shadcn/ui first, 44/46px targets.

---

## 4. Phases

Commit once per phase: `chore(rebrand): P<n> <what>`.

### P1: Unpublish the tattoo-era marketing pages

**Current state (`9e93329`).**
- `router.tsx` lines 144–148: `/refund-policy` → `RefundPolicyPage`, `/features` → `FeaturesPage`, `/pricing` →
  `PricingPage`, `/faq` → `FaqPage`, all unconditional.
- `FeaturesPage.tsx`: "Online booking & deposits", "Digital consent forms", design approvals, client tattoo history,
  "Studio & artist pages … portfolio, reviews and a booking link".
- `FaqPage.tsx`: "SynthCrate is booking and studio-management software for tattoo studios…", commission on bookings,
  deposits, consent forms, "Register your studio", a link to `/pricing`.
- `PricingPage.tsx` lines ~57–58: "Pick a plan for your studio. There is no commission on your bookings: clients pay
  the studio, not SynthCrate." Its plan cards use `planHighlights.ts` ("Up to N artists", "Up to N appointments per
  month"). Help `faq-plans` already says "Everything on SynthCrate today is free."
- `MarketingCtaRow.tsx`: "Register your studio", link to `/pricing`.
- `RefundPolicyPage.tsx`: subscription refunds for studios (26 tattoo/studio/booking hits).
- `shared/seo/siteRoutes.ts` `ROUTE_META` has `/features`, `/pricing`, `/faq`, `/refund-policy` (lines ~30–60), and
  `STATIC_ROUTES` feeds `scripts/prerender-meta.ts` (writes `dist/<route>.html`).
- Backend `SitemapPaths.Marketing` (`SynthCrate.Application/Public/Queries/GetSitemapUrlsQuery.cs` lines 13–16):
  `"/", "/features", "/pricing", "/faq", "/discover", "/contact"`; a frontend test keeps it in step with `siteRoutes.ts`.
- `SiteFooter.tsx` lines 10–13: Privacy Policy, Terms of Service, Refund Policy, Contact.

**Target.**
1. `/features` and `/faq`: delete `FeaturesPage.tsx`, `FaqPage.tsx`, `MarketingCtaRow.tsx` (if no other importer) and
   their exports and tests. Router: `{ path: "/features", element: <Navigate to="/" replace /> }`, same for `/faq`.
   nginx: `location = /features { return 301 /; }` and the same for `/faq`, placed before the SPA fallback.
2. `/pricing` and `/refund-policy`: keep the components (dormant billing); route them only when `FEATURES.billing`
   is on, the same pattern as `/platform/subscriptions`; when off, both `<Navigate to="/" replace />`. No nginx rule
   (the switch is build-time; a 301 would survive turning billing on). Footer: the Refund Policy link renders only when
   `FEATURES.billing` is on.
3. `siteRoutes.ts`: remove `/features` and `/faq` from `ROUTE_META`/`STATIC_ROUTES`; include `/pricing` and
   `/refund-policy` only when `FEATURES.billing` is on (so `prerender-meta.ts` doesn't write them otherwise).
4. Backend `SitemapPaths.Marketing`: `"/", "/discover", "/contact"`. Update the sync test to compare against the
   billing-off route set, and note in its comment that turning billing on must re-add `/pricing`.
5. Any remaining in-app link to the removed pages (`git grep -n -E "to=\"/(features|faq|pricing|refund-policy)\"|\"/(features|faq|pricing)\""`):
   remove the link, list each.

**Tests.** Router test: `/features`, `/faq` redirect to `/`; with billing off, `/pricing` and `/refund-policy` redirect
to `/`; with billing mocked on, they render (follow `router.test.tsx`'s dormant-route pattern). `RouteMetaConsistency`
and the sitemap-sync test updated. Backend unit/integration: `/sitemaps/pages-1.xml` lists exactly `/`, `/discover`,
`/contact`. Footer test: no Refund Policy link with billing off. `PublicContentPages.test.tsx`: drop the removed pages.
Playwright: any spec visiting `/features`, `/faq` or `/pricing` (e.g. the UX7 "every SPA page" test) switches to
`/contact` and `/terms`.

**Help sync.** `git grep -n -i -E "/features|/faq|/pricing|refund" frontend/src/features/help frontend/public/user-manual`:
on 2026-11-28 no article links to these pages. If a hit appears, remove the link and list it; otherwise state "No Help
change: no article or manual section links to the unpublished pages". Tour: none.

**Benchmark note.** Beatport's and Traxsource's public sites are catalog-first; their help and business pages sit in a
footer, not in the main journey (observed 2026-11-28). A music catalog loses nothing by removing pages that describe a
different product, and gains a sitemap that only lists what SynthCrate is.

---

### P2: Neutral copy on live screens

**Known visible hits and their replacements (exact strings).**

| File (at `9e93329`) | Current | Replace with |
|---|---|---|
| `features/auth/components/LoginPage.tsx` line ~128 | "Run your studio. Book clients. Manage your team." | "Charts and new music made with AI." |
| `features/auth/components/ClientRegisterPage.tsx` line ~146 | "Create a client account to book appointments." | "Create a free listener account." |
| same, line ~153 (`CardDescription`) | "Free client account — book, track, and manage your appointments." | "Your plays count toward the charts while you're signed in." |
| `features/public/components/NotFoundPage.tsx` line ~36 | "Discover studios" (and `bg-violet-600 hover:bg-violet-700 text-white` on the home button) | "Browse music" (button restyled with the default `Button` variant, tokens only) |
| `shared/components/ReadOnlyBanner.tsx` lines ~12, ~14 | studio-subscription and "book or change an appointment … contact the studio" messages | both: "Changes can't be saved right now. Please try again later." |
| `shared/components/PlanLimitBanner.tsx` line ~24 | "Ask the studio owner to upgrade the plan." | "This account has reached a plan limit." |
| `shared/api/baseQuery.ts` lines ~158, ~165 (fallback messages) | "Your studio is in read-only mode." / "This studio's plan limit was reached." | "This account is in read-only mode." / "This account's plan limit was reached." |
| `features/platform/components/HelpInsightsPage.tsx` line ~68 | "What studio users searched for…" | "What users searched for…" |
| `features/platform/components/PlanManagementPage.tsx` lines ~125, ~126, ~165, ~242 | "N studio(s) subscribed", "Create your first plan to allow studios to subscribe." | "N subscriber(s)", "Create your first plan." |
| `frontend/public/manifest.json` `description` | "Appointment booking and studio management for tattoo studios." | the `SITE_META_DESCRIPTION` string from `legalEntity.ts` (UX2 placeholder) |

**Plans admin page (labels only).** `PlanManagementPage.tsx` line ~91 shows `maxArtists` ("artists") and
`maxAppointmentsPerMonth` ("appts/mo"); `PlanEditPage.tsx` has inputs for `maxArtists`, `maxAppointmentsPerMonth` and
`maxLocations` (line ~475 "Artists"). These limits belong to the tattoo plan model and nothing in the music product
reads them (the upload limits come from `Upload:*` configuration and trust tiers). **Hide** those three from the list
and the edit form; keep sending their current values unchanged on save (do not null them), so the model is untouched.
Keep the other fields. Record in the run report that the plan model needs redesign with monetization.

**Tests.** Update every test asserting a replaced string (list them). `ClientRegisterPage`, `LoginPage`,
`NotFoundPage`, `ReadOnlyBanner`, `PlanLimitBanner`, `HelpInsightsPage` tests: assert the new strings and no
`/tattoo|studio|appointment|booking/i`. `PlanEditPage` test: the three fields are absent and a save round-trips their
existing values. A small unit test that `manifest.json`'s description equals `SITE_META_DESCRIPTION`.

**Help sync.** `sign-up-listener` and `admin-plans`: check for sentences quoting the replaced strings or naming the
hidden limits; update them if so and list each; otherwise state no change. Tour: `admin-plans-nav` step body ("The
plans on offer and their limits.") stays. Manual: same grep, same rule.

**Benchmark note.** Sign-in and sign-up screens on Beatport and Traxsource speak to music buyers and DJs only. The
listener sign-up now states the one concrete benefit SynthCrate offers signed-in listeners today (plays count toward
charts, per the listener tour).

---

### P3: Brand assets (placeholders)

**Current state.**
- `frontend/public/og-image.png` (1200×630, the default social-share image for every page via `DEFAULT_OG_IMAGE`)
  reads **"TattooOS — Booking & studio management for tattoo shops — Online booking · Deposits · Digital consent forms —
  tattooos.co"**. It is stale: `frontend/scripts/generate-og-image.mjs` already renders "SynthCrate", but with
  `TAGLINE = "Booking & studio management for tattoo shops"` and `SUBLINE = "Online booking · Deposits · Digital consent forms"`
  (lines 17–18), and the PNG was never regenerated.
- `frontend/public/icons/icon-192.png` and `icon-512.png`: a white "T" on violet (TattooOS).
- `frontend/public/favicon.svg`: Vite's default lightning-bolt logo.

**Target.**
1. `generate-og-image.mjs`: `TAGLINE` = the `SITE_TAGLINE` text after "SynthCrate — " ("charts and new music made with
   AI", sentence-cased), `SUBLINE` = "Weekly charts · New tracks · How every track was made". Keep the script's
   "PLACEHOLDER brand asset" comment. Run it; commit the new PNG (under ~300 KB).
2. Add `frontend/scripts/generate-app-icons.mjs` on the same pattern (Playwright Chromium, no new dependency, run
   manually): renders a Bodoni "S" monogram (load `public/fonts/` Bodoni Moda 700 via `@font-face` with a `file://`
   URL) on the After Hours dark canvas `#19161D` in the primary `#863BFF`, writes `public/icons/icon-192.png` and
   `icon-512.png`. Run it; commit both.
3. `favicon.svg`: replace with a hand-written SVG: a rounded square in `#863BFF` with a white serif "S"
   (`font-family: 'Bodoni Moda', Didot, Georgia, serif; font-weight: 700`). Text in SVG is acceptable for a placeholder.
4. `manifest.json` `theme_color`: leave as is (it is not tattoo-related); record it as a design follow-up.

**Tests.** Vitest: `og-image.png` dimensions are 1200×630 and icons 192/512 (read the PNG header); `favicon.svg` has no
`<path` from the old logo (assert it contains `>S<`). Playwright: none.

**Help sync.** No Help change: no article shows or describes these images. No tour change.

**Benchmark note.** Link previews are the first thing a shared track or chart shows on social media; a preview naming
another product undermines the traffic-first plan more than any page copy. Placeholder until design supplies the real
mark (UX6).

---

### P4: Legal pages: remove tattoo-specific statements, keep the structure

**Current state.** Both pages render `LawyerReviewBanner` ("structural outline only … pending review").
- `PrivacyPolicyPage.tsx`: §1 "Personal data we collect" lists booking and appointment records, uploaded designs and
  portfolio images, signed consent records (lines ~38–39), special-category health data from client forms (~42–45), a
  portable tattoo-history profile with body-map locations and tattoo photos (~48–50), photos on "the artist's public
  portfolio" (~58); §2 purposes cite managing bookings, deposits and consent forms and cross-studio sharing (~73–75);
  §3 retains consent forms and body-map data for 7 years "the standard body-art record-retention period" (~83–84).
  §4 Sub-processors, §5 Your rights, §6 Controller and contact.
- `TermsOfServicePage.tsx`: §1 "SynthCrate provides booking, deposit, consent-form, and studio-management tooling for
  tattoo studios and their clients." (~33–34); §3 "Bookings, deposits and payments" (~40–41), governed by each studio's
  policies; §2 Accounts, §4 Acceptable use, §5 Liability and changes.

**Target (removal only; never write new obligations).**
1. Remove every sentence or list item that describes the tattoo product or data it processed (bookings, appointments,
   deposits, consent forms, health data, body maps, tattoo photos, designs, portfolio images, studios, clients,
   cross-studio sharing, body-art retention).
2. A section whose heading is tattoo-specific (Terms §3 "Bookings, deposits and payments") is removed and the rest
   renumbered. A section that becomes empty keeps its heading and gets one paragraph: "[Pending legal review.]"
   Terms §1 becomes: "[Pending legal review: a description of the SynthCrate music catalog service.]"
3. Sections with no tattoo content (rights, controller and contact, sub-processors unless one exists only for the
   tattoo product, e.g. a payments or SMS provider used for bookings: remove that row and list it) stay word for word.
4. "For Legal" in the run report: for each page, every removed sentence verbatim, every section now marked pending,
   and a one-line note that the music product's real processing (accounts, uploaded audio and artwork, AI provenance
   declarations, play events for charts, moderation reports) is not yet described anywhere.

**Tests.** Update the two pages' tests: headings as now numbered, `LawyerReviewBanner` still rendered, no
`/tattoo|studio|booking|deposit|consent form|body.?map|appointment/i`. Axe stays clean (Playwright scan of `/privacy`
and `/terms` in both schemes, already in the UX7 list).

**Help sync.** `git grep -n -i -E "privacy|terms" frontend/src/features/help frontend/public/user-manual`: links to the
pages stay valid; no article quotes their text (verify; list any). Tour: none.

**Benchmark note.** Not a benchmark question: legal text is Legal's (UX8). Engineering's job is not to publish
statements about processing SynthCrate does not do.

---

### P5: Dead tattoo-era email code

**Current state.** `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs`: `RenderArtistInvite` (line ~43,
"You've been added as an artist at {studio}"), `RenderStudioJoinInvite` (~86, "You've been invited to join a studio"),
`RenderStudioRegisteredAdmin` (~164) with the embedded template `Templates/StudioRegisteredAdmin.html`. On `9e93329`
none of the three has a caller outside `EmailRenderer.cs` and its interface.

**Target.** Re-confirm with `git grep -n -E "RenderArtistInvite|RenderStudioJoinInvite|RenderStudioRegisteredAdmin"`. If
still uncalled (tests aside), delete the three methods, their members in `SynthCrate.Domain/Interfaces/IEmailRenderer.cs`
(lines ~13, ~15, ~27), the template file, the now-unused `_studioRegisteredAdminTemplate` field and `LoadEmbeddedTemplate`
helper (if nothing else uses them), and their tests (e.g. the `RenderArtistInvite` case in
`tests/SynthCrate.UnitTests/Services/NotificationServiceEmailTests.cs` line ~36). **Leave the csproj alone:** its item is
the wildcard `<EmbeddedResource Include="Services\MailKit\Templates\*.html" />` (line 44), which simply matches nothing
once the folder is empty. If a caller exists inside a dormant module, leave that method and flag it.

**Tests.** Build green; the remaining renderer tests (verification, password reset, email change) unchanged and green.

**Help sync.** No Help change: these emails are never sent. No tour change.

**Benchmark note.** None; dead code.

---

### P6: Close

1. Full build, unit, integration, frontend, Playwright (both schemes); counts against the baseline, every drop explained.
2. Re-run the §0.3 audit command. **Every remaining hit must be internal** (identifier, comment, type name, log text),
   or inside an excluded path. Paste the classified list into the run report. A remaining visible hit fails the run:
   fix it or STOP with it listed.
3. Also grep the built output: `cd frontend && corepack pnpm build && grep -r -i -l -E "tattoo|booking|consent form|appointment" dist`
   and classify each hit (dormant-module chunks are expected while their code ships in the bundle; list them).
4. Docs: `architecture.md` (Module Map: removed pages; any AllowAnonymous row unaffected), `frontend.md` (pages
   routed behind `FEATURES.billing`, the two asset scripts), `seo.md` (sitemap pages list), `copy-placeholders-2026-11-28.md`
   (new strings; §2 rows resolved by this run, with what happened to each page), `ui-reference-2026-11-28.md` §1
   untouched unless a row there is now wrong.
5. Run report: progress, counts, the audit list before and after, "For Legal", open decisions 1–3, self-check.

---

## 5. Do not build blind

New marketing pages (features, FAQ, pricing) · new legal text · a redesigned plan model or prices · a real logo or
brand palette change · renaming internal identifiers or database columns · rewriting dormant modules' copy · turning
any feature switch on.

---

## 6. Final self-check (record each)

- Clean Release build, no new warning codes; all suites green; counts explained.
- `git diff --stat main -- '*.csproj' package.json pnpm-lock.yaml` empty.
- §0.3 audit: zero visible hits outside the excluded paths.
- `/features`, `/faq` → 301 (nginx) and SPA redirect; `/pricing`, `/refund-policy` unreachable with billing off;
  sitemap pages shard = `/`, `/discover`, `/contact`.
- `og-image.png`, icons and favicon regenerated; no "TattooOS" or "T" icon left in `frontend/public`.
- Legal pages: banner present; "For Legal" section complete.
- No change inside dormant module folders, `Plan` entity, `PlanLimitService`, migrations.
- No PII in logs. Axe clean on every page touched, light and dark.

---

## 7. Final deliverable

**Files (expected):** `frontend/src/app/router.tsx`, `frontend/nginx.conf.template`, `shared/seo/siteRoutes.ts`,
`shared/components/{SiteFooter,ReadOnlyBanner,PlanLimitBanner}.tsx`, `shared/api/baseQuery.ts`,
`features/auth/components/{LoginPage,ClientRegisterPage}.tsx`, `features/public/components/{NotFoundPage,PrivacyPolicyPage,TermsOfServicePage}.tsx`,
`features/public/index.ts`, deleted `FeaturesPage.tsx`, `FaqPage.tsx`, `MarketingCtaRow.tsx` (+ tests),
`features/platform/components/{HelpInsightsPage,PlanManagementPage,PlanEditPage}.tsx`, `frontend/public/{manifest.json,og-image.png,favicon.svg,icons/icon-192.png,icons/icon-512.png}`,
`frontend/scripts/generate-og-image.mjs`, `frontend/scripts/generate-app-icons.mjs` (new),
`SynthCrate.Application/Public/Queries/GetSitemapUrlsQuery.cs`, `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs`,
`SynthCrate.Domain/Interfaces/IEmailRenderer.cs`, deleted `Templates/StudioRegisteredAdmin.html`, tests, docs listed in P6, the run report.

**Commits:** `chore(rebrand): P1 unpublish tattoo-era marketing pages`, `chore(rebrand): P2 neutral copy on live screens`,
`chore(rebrand): P3 placeholder brand assets`, `chore(rebrand): P4 remove tattoo-specific statements from legal pages`,
`chore(rebrand): P5 delete unused tattoo-era email renderers`, `docs(rebrand): P6 close and run report`.
