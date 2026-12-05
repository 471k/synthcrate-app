# Prompt: DDEX follow-ups, page weight, taken-down release edits (D43, 2026-12-05)

**Requester:** Phi · **Origin:** Desktop chat 2026-12-05 13:20, Phi picked all four of "Page weight", "Taken-down release
covers", "DDEX follow-ups" and "Reconcile TODO §0" (the TODO is D44, its own prompt). PD74 (a): this run carries the D42
records. Decisions PD75 (taken-down rule) and PD76 (GitHub) are on form sheet `2026-12-05e`; **read their rows in
`claude-shared\handoffs\desktop-decisions-2026-11-30.md` before starting** (§1 says what each answer changes). Facts read
by Desktop from `main` (`bb169c6`) at 13:10–13:28. · **Mode:** fully autonomous, no user present. Never stop to ask; a
STOP ends that part and is reported; the other parts go on.
**GitHub:** only what PD76 allows. With PD76 (a): three app branches, **in this order**, each one PR merged when the **7**
required checks pass, merge commit; the next branch starts from the updated `main`. No direct push to `main`, no
force-push, no `--admin`, no empty commits, no closing keyword followed by `#<number>`. No checks within 10 minutes →
close and reopen the PR once. Poll `gh run list --commit <full sha>`; allow 30 minutes for post-merge CI. PR bodies end
with your session's attribution lines. With PD76 (b) or no row: build and commit every branch locally, push nothing.
**Test rule (PD65):** a test outside the change that fails once → rerun the affected suites in full once; push only if
that run is entirely green; record both failures and add them to the watch list. `e2e/scroll-restoration.spec.ts` may be
rerun alone once. Local Playwright with `PLAYWRIGHT_PORT=5180`.
**LF rule (D42):** shared files stay LF. Append log lines with `printf '%s\n' … >> log.md`; any Python rewrite uses
`newline=""`; prove LF with CR bytes counted in Python, not `grep -c $'\r'`.

## 0. Live-state check (STOP and report if a line differs)
```bash
git status --short                                              # empty (dirty → `chore: checkpoint before weight-covers-ddex`, never a stash)
git branch --show-current                                       # docs/preview-check-2026-12-05 (D42 left it checked out)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # bb169c6 twice
git rev-parse --short docs/preview-check-2026-12-05             # bcbe2e8 (1 commit on bb169c6, two docs/claude/ files)
gh pr list --state open --json number                           # []
git checkout main
```
Baseline on `bb169c6`: unit 2067, integration 490, Vitest 1649, Playwright 240, `test:csp` 14, lint 0 errors / 7 warnings.

## 1. Decisions
Taken: PD38 (AI-only), AS1/PD54 (label rule), PD65, PD67, DL2 (no delete under moderation, 409, 2026-12-01), the
2026-12-01 Decisions Log row "the owner of a taken-down release may still change or remove its cover" (Part C revisits it
under PD75), D21 CE3 (Google sign-in loads only where its button is, `shared/utils/loadGoogleIdentity.ts`), PD74 (a).
Read from the decisions file:
- **PD75** (taken-down release edits): (a) lock rename and cover change/remove while the release is taken down, admin
  passes → Part C as written. (b) lock the cover only → Part C without the rename refusal. (c) keep today's behaviour →
  skip Part C, add a Decisions Log row "PD75 (c): kept". No row → skip Part C, say so.
- **PD76** (GitHub): see the header.
Open, not to be guessed: anything Part B's measurements turn up that needs a product call (record it as a question).

## Part A. DDEX follow-ups + the D42 records (docs only) — branch `docs/ddex-followups-2026-12-05`
From `main`: `git checkout -b docs/ddex-followups-2026-12-05 main && git merge --no-ff docs/preview-check-2026-12-05`
(PD74: brings `run-report-preview-check-2026-12-05.md` and `overnight-prompt-preview-check-2026-12-05.md`).
Update `docs/specs/ddex-ai-disclosure-mapping.md` (73 lines; "Open, for Desktop" items 1–3 at lines 66–73) with what
Desktop found on 2026-12-05. Add the sources to the "Sources read" table with that date, change each **to verify** that
this settles, and keep anything not settled marked as such:
1. **Roles (AVS edition 12, 2026-09-15, `service.ddex.net/dd/DD-AVS-CURRENT/dd/avs_ContributorRole.html`).** Confirmed:
   `Composer`, `Lyricist`, `ComposerLyricist`, `Vocalist` (child of `Musician`, parent of `LeadVocalist` and
   `BackgroundVocalist`), `Musician`, `MixingEngineer`, `MasteringEngineer`, `Arranger`, `StudioProducer`. Not seen:
   `ComposerAndOrLyricist` (the DDEX knowledge base says standards from 2020 on carry it, `kb.ddex.net` "Writer roles";
   the AVS page read was cut off, so: **to verify**), `Instrumentalist`. Mapping: composition → `Composer`; lyrics →
   `Lyricist`; both by the same contributor → `ComposerLyricist`; vocals → `Vocalist`; instrumentation → `Musician`
   (`ddexC:Contributor/InstrumentType` is deprecated, DDEX recommends the role for instruments; no instrument detail is
   exported); post-production → `MixingEngineer` and `MasteringEngineer`.
2. **The AI contributor's name.** `ddexC:Contributor` (`service.ddex.net/dd/DD-ERN-432/dd/ddexC_Contributor.html`) is a
   choice of exactly one of `ContributorPartyReference` or `SpecialContributor`, so a `GenerativeAI` contributor has
   **no Party and no PartyName**. It has `DisplayCredits` (0-n, free text). Proposal (not decided, **to confirm against a
   recipient's ingestion guide before building**): generator and tool names, with version, go in that contributor's
   `DisplayCredits` ("Suno v5"). `avs:SpecialContributorType` (AVS 12) = `GenerativeAI`, `Traditional`, `UserDefined`,
   `VariousArtists`.
3. **YouTube "unknown"** (`support.google.com/youtube/answer/17124251`, read 2026-12-05): YouTube needs ERN 4.3.2 or
   later; its DDEX designations are Fully / Partly / No Gen AI; `unknown` exists only in YouTube's CSV `contains_ai`
   column, and a delivery with no value is read as unknown. So it is YouTube's own, not DDEX. SynthCrate never sends it
   (a declaration is required to publish); on import, no `ContainsAI` already means "the creator declares by hand".
4. **A later standard.** AVS 12 (`kb.ddex.net/reference-material/current-allowed-value-sets`) adds no AI-related
   `ContributorRole`. Spotify adopted the DDEX-based disclosure in September 2025 and shows "AI credits" (lyrics, vocals,
   instrumentals, production) in song credits since April 2026; Apple Music's Transparency Tags (March 2026: artwork,
   track, composition, music video) are its own. Write: no v2 trigger found; recheck at the next AVS edition.
5. Mark the per-role export as SynthCrate's rule (benchmark: Spotify's five areas match SynthCrate's five parts).
Decisions Log row: **DX1** "DDEX mapping v1.1: roles confirmed (AVS 12); the AI contributor's names go in
`DisplayCredits` (proposal, to confirm with a recipient); YouTube 'unknown' is YouTube's, never sent". Help: **no Help
change** (spec only). Commit `docs(specs): DDEX mapping v1.1, roles and the AI contributor (DX1)`, body `[skip-help-sync]`.
No suite needed beyond `git diff --stat main` (docs only); the 7 checks run on the PR. PR title
`docs(specs): DDEX mapping v1.1 and the D42 records`. Merge on green (PD76 a); `git checkout main && git pull --ff-only`;
then `git branch -d docs/preview-check-2026-12-05` (PD74: merged) and keep `docs/ddex-followups-2026-12-05` for a later
`-d` (name it in the report).

## Part B. Page weight — branch `feat/route-splitting-2026-12-05`
From the updated `main`.
**Facts on `bb169c6`.** `frontend/src/app/router.tsx` (302 lines) imports every page eagerly at the top (lines 4–25,
e.g. `import { ChartPage, ChartsAdminPage } from "@/features/plays";`) and has no `lazy` route; `createBrowserRouter`
at line 302; `routes` is exported and used by `src/app/__tests__/router.test.tsx` and `router.billing.test.tsx` through
`createMemoryRouter`. The only dynamic imports today: `ImageCropDialog` (two editors) and the dev switcher
(`main.tsx:22,27`). A stale local `frontend/dist` (2026-12-03) has one entry chunk `index-*.js` of 1,554,760 bytes
(441,076 gzip) plus `ImageCropDialog-*.js` 28,862 bytes; `vite.config.ts` has no `build` options. Leaflet is imported
only by `features/platform/components/LiveTrafficPage.tsx` (admin). Google sign-in already loads only where its button
is (D21 CE3), so that queue note is closed. The crawler shell (`frontend/nginx.conf.template:225-227`, server HTML from
`/api/v1/public/seo-shell/...`) doesn't run the bundle and is unaffected. `public/sw.js` (`synthcrate-shell-v6`)
precaches only `/` and `/manifest.json` and serves `/assets/` cache-first, so new hashed chunks cache on first use.
**B1 Measure on `main` first (record in the report).** `pnpm build`; every emitted chunk with raw and gzip bytes; the
top packages in the entry chunk (sum `sourcesContent` lengths per `node_modules/<pkg>` from a one-off
`vite build --sourcemap` written to a temp folder, not committed; no new package). Then, on `pnpm preview`, a Playwright
script under `.claude/skills/run-synthcrate-app/.run/` (not committed): for `/`, `/discover`, `/charts/top-100` and one
public track page, at 360 px with CDP CPU throttling 4× and network `Fast 3G`-like (1.6 Mbps down, 150 ms RTT), 3 runs
each: transferred JS bytes, `domContentLoaded`, LCP (PerformanceObserver), median. The API isn't needed for the JS
numbers; if a page needs data, run `start.sh` for the API and point preview's proxy at it, or record that LCP is the empty
state and say so.
**B2 Split by route.** Convert every page route in `router.tsx` to React Router's route `lazy`
(`lazy: async () => ({ Component: (await import("@/features/...")).PageName })`, react-router-dom 7.18). Keep eager: the
layouts, `RoleGuard`, `AppRoot`, `ScrollRestorationRoot`, `ErrorBoundary`, the providers. Import each page from its own
file, not the feature barrel, wherever the barrel would pull the whole feature into one chunk; record which you changed.
Give the root a `HydrateFallback` (a `role="status"` element with the app's existing loading pattern, no layout jump) so
a first load on a lazy route never shows a blank page. No new visible indicator for in-app navigations (the current page
stays until the next one is ready); if B3 shows navigations waiting over about 300 ms, record it as a question.
**Stale chunks after a deploy:** in `main.tsx`, a `vite:preloadError` listener that reloads once, guarded by a
sessionStorage timestamp (no second reload within 10 s; if storage throws, don't reload), `event.preventDefault()` only
when it reloads. No `console.*`; use the app's existing client error path if there is one, otherwise nothing.
**Budget:** `frontend/scripts/check-bundle-size.mjs` (no new package) reads `dist/assets`, gzips the entry chunk and
fails above a budget = the measured post-split entry gzip + 10 %, rounded up to 5 KB, written in the script with the
measurement date. `package.json` script `check:bundle`; add one CI step `pnpm check:bundle` right after
`pnpm build` in `.github/workflows/ci.yml`'s frontend job (flag it in the report: a CI change).
**B3 Measure again** with the same script; record before/after per page and the new chunk list.
**Tests:** router tests updated for lazy routes (await the page, don't weaken assertions); a Vitest for the reload guard
(reloads once, not twice within 10 s, not when storage throws); Playwright: the full suite green, plus one spec that a
deep link to a lazy route (`/discover`, a track page, an admin page as admin) renders its heading with no console error;
`pnpm test:csp` green (chunks are same-origin). Help: **no Help change** (no user-visible behaviour). Decisions Log rows:
**PW1** route-level lazy loading (what stays eager, the barrel changes), **PW2** reload once on `vite:preloadError`,
**PW3** the bundle budget and its CI step (numbers). Benchmark note in the report: route-based code splitting is the
standard approach for SPA entry size; cite the B1/B3 numbers, no outside claims beyond that.
Commits (scope = feature folder): `perf(app): load each page route on demand (PW1)`, `fix(app): reload once when a chunk
is missing after a deploy (PW2)`, `ci(frontend): fail the build above the entry-chunk budget (PW3)`, records
`docs(claude): record PW1-PW3` (body `[skip-help-sync]` where no Help file changes). Full suite; PR
`perf(app): route-level code splitting and a bundle budget`; body: B1/B3 table. Merge on green (PD76 a); pull.

## Part C. Taken-down release edits (only per PD75) — branch `fix/taken-down-release-edits-2026-12-05`
From the updated `main`.
**Facts on `bb169c6`.** `UpdateReleaseHandler` (`Application/Catalog/Commands/CreatorCatalogCommands.cs:50-61`) loads
through `CatalogOwnershipGuard.LoadOwnedReleaseAsync` (404 for others, admin passes), refuses a suspended owner, then
`release.Rename(...)`; no status check. `Application/Catalog/Covers/ReleaseCoverCommands.cs:18-20` says so on purpose:
"UpdateRelease has no taken-down refusal, so neither do these" (start upload :34-46, complete :83-95, remove :146-156).
Elsewhere: `Release.Hide` refuses a taken-down release (`Domain/Entities/Release.cs:93-94`); creator delete under
moderation is a 409 `ConflictException` (DL2, `Catalog/Delete/CatalogDeleteCommands.cs:138,178`); appeal upheld restores
through `ModerationTargets.RestoreAsync`.
**Change (PD75 a; for b, leave `UpdateRelease` alone).** While `release.Status == ReleaseStatus.TakenDown` and the caller
isn't admin: `UpdateRelease`, start/complete cover upload and remove cover throw `ConflictException` with one shared
message, e.g. "This release was taken down by moderation, so it can't be changed. You can appeal the decision from
Moderation notices." (copy is a placeholder for Marketing; keep it in one constant). The check sits after the ownership
guard (another user still gets 404) and before any storage call (no orphan staging object). Update the comment at
`ReleaseCoverCommands.cs:18-20`. Inventory, don't change: every other owner write that can reach a taken-down release or
its tracks (track edits, provenance save, audio, publish), with what each does today; list it in the report for Desktop.
Frontend: on the creator's release card/page, a taken-down release shows the cover and title read-only with that notice
and a link to Moderation notices; the cover editor and rename control aren't rendered (a 409 still shows its message if
reached).
**Tests:** integration per command: owner of a taken-down release → 409, nothing changed (title, `CoverObjectKey`, no new
staging object); admin → allowed; another user → 404 (existing tests stay); a creator-hidden release stays editable;
after an upheld appeal the owner can edit again. Vitest: the read-only card with the notice and link; loading/error/empty
states of the card unchanged.
**Help (definition of done):** `helpContent.ts` articles `creator-release-cover` (id at line 726) and
`creator-moderation-notices-and-appeals` (line 615): one sentence each that a taken-down release can't be changed until
the decision is reversed on appeal; the same sentences in `frontend/public/user-manual/index.html`; tours: check
`frontend/src/features/help/tours/` for a cover or release step and update it, or say none applies. Decisions Log row
**PD75** (the choice, the refused commands, 409, admin passes) and mark the 2026-12-01 row "superseded by PD75" (for
(b): "partly superseded"). Benchmark note: distributors lock artwork once a release is delivered (CD Baby) and B2B
moderation keeps the decided item unchanged until review; SynthCrate locks only while taken down.
Commits: `fix(catalog): lock a taken-down release against owner edits (PD75)`, `docs(help): taken-down releases can't
be edited`, records. Full suite; PR `fix(catalog): taken-down releases can't be edited by their owner`. Merge on green
(PD76 a); pull.

## Do not touch
Moderation actions, appeal logic, strikes and ground codes; detection; the label rule; Discover's layout and density
tests; the SW strategy beyond what B2 needs (if `sw.js` changes at all, bump `CACHE_NAME`); `chore/extraction`,
`chore/codeql-and-local-redis`, commit `c2508a9` (the repo is public); CD stays disabled; dormant modules (Billing and
Subscriptions, PromoCodes, Referrals, payment plumbing) stay off; the consultation repo (D44). Constraints: no new npm or
NuGet packages without flagging; RTK Query for data, no `useEffect` for fetching; TypeScript strict, no `any`; explicit
C# types, no `var` for non-obvious types; MediatR + FluentValidation, no logic in endpoints; every endpoint keeps its
`.RequireAuthorization`; OwnershipGuard + 404 tests on owned writes; no PII in logs; no IPs in clear; no secrets; Serilog
only; tests ship with every change.

## Self-check per branch
Clean build; every suite green (or PD65 applied, both failures recorded); `dotnet format --verify-no-changes`; only the
files the part names changed (`git diff --stat main`); Help updated where the part says so; no do-not-touch drift.

## Close
Run report `docs/claude/run-report-weight-covers-ddex-2026-12-05.md` (in Part C's branch, or Part B's if C is skipped):
per part what was built, measurements, deviations, the Part C inventory, Help surfaces, tests, known gaps, verify
commands; copy this prompt to `docs/claude/overnight-prompt-weight-covers-ddex-2026-12-05.md`.
`claude-shared\handoffs\code-report-weight-covers-ddex-2026-12-05.md` (PR numbers, merge commits, checks, post-merge CI,
new baseline, branches left for a later `-d`, README row verbatim), handoff refresh, LF log lines.
