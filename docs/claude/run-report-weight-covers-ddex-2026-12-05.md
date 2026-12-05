# Run report: DDEX follow-ups, page weight, taken-down release edits (D43, 2026-12-05)

Prompt: `docs/claude/overnight-prompt-weight-covers-ddex-2026-12-05.md` (Desktop's D43). Run by Claude Code on
2026-12-05 from about 13:35 to 14:55 (Europe/Paris), autonomously.

**Decisions available:** PD74 (a) yes. **PD75 and PD76 had no row** in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`
(the file ends at PD74, last changed 13:16), and the form (sheet `2026-12-05e`) had no submission. I checked at the start,
mid-run and at 14:48, before the close (still no row, no submission after PD74's). So, as the prompt says for "no row":
- **GitHub: local only.** Every branch is built and committed locally; nothing is pushed, no PR, nothing merged.
- **Part C: skipped.** I still made its inventory, read-only, for PD75 (below).

| Part | Branch (local) | Commits | Status |
|---|---|---|---|
| A. DDEX v1.1 + D42 records | `docs/ddex-followups-2026-12-05` | merge of `docs/preview-check-2026-12-05` (`bedc5f5`) + `ca1bb87` | done, not pushed |
| B. Page weight | `feat/route-splitting-2026-12-05` | `ac14d1f` PW1, `b80a264` PW2, `5378338` PW3, `6e0f603` PW4, records | done, not pushed |
| C. Taken-down release edits | — | — | skipped (no PD75 row); inventory below |

Both branches start from `main` = `bb169c6`. Part B didn't start from an updated `main`, because Part A wasn't merged.

## 0. Live state

- Every line matched but one:
  - clean tree, on `docs/preview-check-2026-12-05`;
  - `main` = `origin/main` = `bb169c6`;
  - `docs/preview-check-2026-12-05` = `bcbe2e8` (1 commit, the two `docs/claude/` files).
- **Differed:** `gh pr list --state open` returned **#55 and #56**, not `[]`. Both are Dependabot groups, opened
  2026-12-05 at about 02:55:
  - #55: npm, 7 updates (`frontend/package.json` and the lockfile);
  - #56: NuGet, 4 updates (four `.csproj` files).
- **Why I went on (deviation 1):** the run was local only (no PD76), so nothing would be pushed or merged and two bot
  PRs couldn't interfere with it. I didn't touch either PR; they need triage.

## Part A. DDEX mapping v1.1 + the D42 records (`docs/ddex-followups-2026-12-05`)

- `git merge --no-ff docs/preview-check-2026-12-05` (PD74 (a)) brings in `run-report-preview-check-2026-12-05.md` and
  `overnight-prompt-preview-check-2026-12-05.md`.
- `docs/specs/ddex-ai-disclosure-mapping.md` went from 73 to 113 lines, CRLF kept:
  - status line v1.1 (DX1);
  - a second sources table dated 2026-12-05, with Desktop's reads;
  - the five role rows changed from **to verify** to **verified (AVS 12)**: `Composer`, `Lyricist` (`ComposerLyricist`
    when both are by one contributor), `Vocalist`, `Musician` (no `InstrumentType`, deprecated), `MixingEngineer` +
    `MasteringEngineer`;
  - tool, generator and version rows: the `GenerativeAI` contributor's `DisplayCredits`, marked **proposal, to confirm
    with a recipient**;
  - import rows for `ComposerLyricist` and `DisplayCredits`;
  - sections "YouTube's unknown", "The per-role export is SynthCrate's rule" (Spotify benchmark) and "Later standards"
    (no v2 trigger; recheck at the next AVS edition);
  - "Open, for Desktop" items 1–4 struck or narrowed.
- **Still to verify:** whether AVS 12 carries `ComposerAndOrLyricist`, and the `DisplayCredits` proposal against a
  recipient's ingestion guide.
- Decisions Log row **DX1**. No Help change (spec only).
- `git diff --stat main`: 4 files (the spec, `architecture.md`, the two D42 files).
- The spec facts are Desktop's reads, recorded as such; I didn't re-fetch the DDEX pages.

## Part B. Page weight (`feat/route-splitting-2026-12-05`)

### B1. Measured on `main` (`bb169c6`)

**Build** (`tsc -b && vite build && prerender-meta`, Vite 8.4 / Rolldown). One entry chunk plus the crop dialog:

| Chunk | Raw bytes | Gzip (level 9) |
|---|---|---|
| `index-*.js` (entry) | 1,567,295 | 445,418 |
| `index-*.css` | 100,150 | 21,355 |
| `ImageCropDialog-*.js` | 28,862 | 8,540 |
| `ImageCropDialog-*.css` | 1,050 | 438 |

**Top packages in the entry chunk:** sum of `sourcesContent` characters per package, from a one-off
`vite build --sourcemap` into a temp folder, not committed. App source was 1,208,765 characters.

| Package | Characters | Package | Characters |
|---|---|---|---|
| react-dom | 635,226 | @microsoft/signalr | 176,153 |
| leaflet | 450,174 | react-hook-form | 159,107 |
| react-router | 412,099 | tailwind-merge | 110,492 |
| zod | 370,847 | sonner | 69,793 |
| @reduxjs/toolkit | 212,767 | lucide-react | 62,333 |

**Page timings.** The script is `.claude/skills/run-synthcrate-app/.run/pw-perf.mjs` (not committed):
- setup: 360 px, CDP CPU throttling 4×, network 1.6 Mbps down / 150 ms RTT / 750 kbps up, cache disabled, service worker
  blocked, a fresh context per run, 3 runs per page, medians;
- data: real, from the local API (`start.sh`) and the seeded demo creator's track;
- "ready" means a visible `h1`, no "Loading" line in `main`, then the network quiet for 500 ms;
- LCP is read with a buffered `PerformanceObserver`.

### B2. What changed

- **PW1, `frontend/src/app/router.tsx`.**
  - Every page route has `lazy`. The helper `page(load)` keeps the `ErrorBoundary` the signed-in pages had;
    `publicPage(load)` adds none, as before. Each page is imported from its own file, never from a barrel.
  - Dormant Billing, Pricing and Refund routes keep their switch: lazy when on, `<Navigate>` when off.
  - `IndexRedirect({ home })` and `NotFoundRoute({ Page })` get their page from the lazy route. `routes` is typed
    `RouteObject[]`.
  - **Eager:** the four layouts, `AppLayout`, `RoleGuard`, `AppRoot`, `ScrollRestorationRoot`, `ErrorBoundary`, the
    providers and every `<Navigate>`.
  - The root has `HydrateFallback: RouteHydrateFallback`: a `<main className="min-h-screen p-4">` holding
    `<p role="status" className="text-sm text-muted-foreground">Loading…</p>`, the app's existing loading pattern.
  - No indicator for in-app navigations: the current page stays until the next one is ready.
- **Barrel imports changed to file imports:** before this, they pulled Discover, Home, PublicCreator, ModerationQueue,
  ModerationNotices and FeedbackInbox back into the entry chunk.
  - `app/store.ts`: `publicApi` from `features/public/publicApi`.
  - `layouts/AdminLayout.tsx`: `feedbackApi`, `moderationApi`.
  - `layouts/ArtistLayout.tsx`: `FeedbackDialog`, `moderationApi`.
  - `layouts/OwnerLayout.tsx`: `FeedbackDialog`.
  - `features/help/components/ContactSupportPanel.tsx`: `feedbackApi`, `SupportRequestForm`, `SupportTicketThread`.
- **PW2, `frontend/src/app/chunkReload.ts`**, installed in `main.tsx` before the first render. A `vite:preloadError`
  listener reloads once:
  - a sessionStorage timestamp `synthcrate:chunk-reload-at` blocks a second reload within 10 s;
  - nothing reloads when storage throws;
  - `preventDefault()` is called only when it reloads.
  - There is no `console.*`, and no client error path exists, so nothing is reported.
  - The built entry wraps every route import in Vite's preload helper, which dispatches `vite:preloadError` (checked in
    the output).
- **PW3, `frontend/scripts/check-bundle-size.mjs`** (no new package).
  - It reads `dist/index.html`'s module script and gzips that chunk with Node's default level.
  - Budget **325 KB** (1 KB = 1024 bytes): the entry measured after the split, 301,278 bytes = 294.2 KB, + 10 % =
    323.6, rounded up to 5. The measurement date is in the script.
  - `package.json` gets `"check:bundle"`, and `.github/workflows/ci.yml` gets one step, "Entry chunk within its budget
    (PW3)", right after `pnpm build` in the frontend job. **This is a CI change.**
  - The script takes an optional dist folder and budget, for its test.
- **PW4, `PlatformOverview.tsx`** (found by PW1, commit `6e0f603`):
  - the first full Playwright run failed `mobile-header.spec.ts` "admin at 1024px and 200% text: no sideways scroll", in
    both themes, every time (27 px of sideways scroll);
  - `main` showed the same 27 px in a diagnostic run once the page had settled, so the bug was already there: at 200%
    text, each admin tool card's text span kept its longest word ("recorded") whole and widened the card past the page;
  - the test passed on `main` (6 of 6) only because it measured before the dashboard was laid out; with the page
    loaded on demand it measures after;
  - fix: the text span is `min-w-0 break-words`; a Vitest case pins the classes (jsdom has no layout). The
    mobile-header suite then passed 96 of 96 (two repeats).

### B3. Measured again (same scripts)

**Entry chunk:** 1,567,295 → **980,314 bytes raw**, gzip (level 9) 445,418 → **300,802**. `check:bundle` reports
294.2 KB at Node's default level, against the 325 KB budget.

The build now emits 109 JS files: one chunk per page plus shared chunks. Public page chunks (raw / gzip):

| Chunk | Raw / gzip |
|---|---|
| `DiscoverPage` | 10,432 / 3,976 |
| `ChartPage` | 5,069 / 2,043 |
| `HomePage` | 4,448 / 1,719 |
| `PublicTrackPage` | 4,287 / 1,582 |

The largest page chunk is the admin `LiveTrafficPage` (Leaflet), 167,362 / 48,916. Leaflet left the entry chunk.

**Before and after, per page** (medians of 3; JS = bytes transferred for scripts, gzip on the wire):

| Page | JS before | JS after | DCL before → after (ms) | LCP before → after (ms) |
|---|---|---|---|---|
| `/` | 467,722 (2 files) | 339,199 (18) | 4,284 → **3,058** | 5,372 → **3,440** |
| `/discover` | 467,722 (2) | 342,769 (21) | 4,375 → **3,200** | 5,520 → **3,528** |
| `/charts/top-100` | 467,722 (2) | 339,151 (17) | 4,439 → **3,218** | 5,888 → **4,740** |
| `/track/ef10-check-track` | 467,722 (2) | 334,256 (12) | 4,200 → **3,160** | 4,616 → **3,480** |

Both columns include Apple's sign-in script (about 18 KB), which `index.html` loads on every page (see observations).

**In-app navigation.** Script `pw-nav.mjs`: 1280 px, same throttling, from the home page, time from the click until
the new page's `h1` shows (medians of 3):

| Navigation | `main` (ms) | Branch (ms) | Difference |
|---|---|---|---|
| Home → Discover | 1,309 | 1,696 | +387 |
| Home → Charts (Top 100) | 938 | 1,191 | +253 |
| Home → track page | 1,068 | 1,157 | +89 |

The runs were noisy, spanning 977–1,820 ms. Discover and Charts wait about 250–390 ms longer under 4× CPU and Fast 3G,
because the page chunk is fetched after the click. That passes the prompt's "about 300 ms" mark, so it's question
**PW-Q1** below. `main`'s numbers come from a temporary worktree build of `bb169c6`, removed afterwards.

**Benchmark note:** route-based code splitting is the standard way to cut an SPA's entry size. Here it removed 37 % of
the entry chunk (raw), 27 % of the JS each measured page transfers, and about 1.1–1.2 s of DOMContentLoaded and
1.1–2.1 s of LCP, on the B1/B3 setup.

## Part C. Skipped: no PD75 row

Nothing was changed: no handler, no frontend, no Help. **Inventory for PD75** (read-only, from `bb169c6`): what the owner
of a **taken-down** release, or of a track on it, can do today. Admin passes every check, and another user gets 404
everywhere.

| Owner write | Handler | On a taken-down release or its tracks today |
|---|---|---|
| Rename the release | `UpdateReleaseHandler` (`CreatorCatalogCommands.cs:50`) | **Allowed** (no status check) |
| Start, complete or remove the cover | `ReleaseCoverCommands.cs:34, 83, 146` | **Allowed**, on purpose (comment at `:18-20`) |
| Add a new track to the release | `CreateTrackHandler` (`CreatorCatalogCommands.cs:86`) | **Allowed** (no status check); the new track starts `Uploaded` |
| Edit a track's title or genre | `UpdateTrackHandler` (`:127`, `Track.Edit`) | **Allowed**, even on a `TakenDown` track |
| Save a track's provenance | `SaveTrackProvenanceHandler` (`ProvenanceCommands.cs:34`) | **Allowed** (no status check) |
| Upload audio | `UploadCommands.cs:43`, `Track.AttachOriginal` | Refused unless the track is `Uploaded` or `Failed` (business rule); a `TakenDown` or `Published` track is refused |
| Publish a track | `PublishTrackHandler`, `Track.Publish` | Refused unless the track is `Processed`. A `Processed` track on a taken-down release **can** be published; the release stays `TakenDown` (only a `Draft` release is published with it), so it isn't public |
| Hide | `Release.Hide`, `Track.Hide` | Refused on a taken-down release or track |
| Delete | `CatalogDeleteCommands.cs:138, 178` | Refused, 409 (DL2) |

**For Desktop:** PD75 (a) as written covers the first two rows. Rows 3–5 (adding a track, track edits, provenance) stay
open under (a) and (b) unless the prompt widens.

## Deviations

1. **§0 open PRs:** #55 and #56 (Dependabot) instead of `[]`. I went on, local only (above).
2. **Preview server:** `vite preview` sends no compression, so its JS numbers would have been raw bytes, unlike
   production nginx (`gzip on`, level 5). The timing runs used `pw-serve.mjs` (not committed) instead: it serves
   `dist` with gzip level 5, falls back to the SPA, and proxies `/api` to the local API, the same way nginx does.
3. **LCP setup:** the first runs read LCP before the page had its data (`networkidle` came during script parsing under
   4× CPU). The final script waits for a visible `h1` and no "Loading" line. Only the final runs are reported.
4. **Records on Part B's branch:** the run report and the prompt copy are there, because Part C was skipped (as the
   prompt says). PW1–PW3 are in `architecture.md` on Part B's branch, DX1 on Part A's.
5. **Part C inventory made although Part C was skipped:** read-only, so Desktop has it for PD75.
6. **PW4 is outside the prompt's Part B list:** a one-class layout fix on the admin overview, needed because PW1
   exposed it in an existing e2e test (above). It's a pre-existing reflow bug, not a test change.
7. **Dormant page chunks:** Billing, PromoCode, Subscriptions and Referrals pages are still emitted as chunks, because
   `FEATURES` is read at runtime, but they're never requested while their switch is off.

## Findings and questions

**Finding (watch list), Clock sweep red since 2026-11-30.**
- The scheduled "Clock sweep" workflow has failed on every run since 2026-11-30: 5 runs; the last success was
  2026-11-29.
- Only `RedisAiDetectionQuotaIntegrationTests` fails, 3 to 7 of its tests per backend leg, with a
  `RedisTimeoutException` on `FLUSHDB` in `InitializeAsync` while the test host runs under libfaketime. Frontend legs
  and the other backend tests pass.
- CI on `main` is green; the sweep isn't a required check.
- Likely cause: the faked clock in the test host vs the Redis client's timeouts. A small-fix candidate (exclude that
  class from the sweep, or give it a real clock). Not touched; not in D43's scope.

**Observation:** `index.html` still loads Apple's sign-in SDK (`appleid.auth.js`) on every page, about 18 KB on the
wire, as Google's script did before D21 CE3. It's outside D43's scope; loading it only where the Apple button is would
mirror CE3. No question proposed.

**Question PW-Q1 for Phi:** in-app navigations to Discover and Charts now wait about 250–390 ms longer on a throttled
phone, while the page chunk loads.
- (a) **Prefetch the public page chunks when the browser is idle after the first load** (Discover, Charts, track,
  release, genre, artist), so navigations cost what they did before. *Recommended:* about 25 KB gzip in total.
- (b) Prefetch a route's chunk when its link is hovered or focused.
- (c) Leave it: first loads are 1.1–2.1 s faster, and a navigation is 0.1–0.4 s slower on a slow phone.

## Help surfaces

No Help change: no user-visible behaviour changed. Pages look the same; only when their code downloads changes.

## Tests

| Suite | `main` baseline | This branch |
|---|---|---|
| Backend build / `dotnet format --verify-no-changes` | — | clean / clean |
| Unit | 2067 | 2067 |
| Integration | 490 | 490 |
| Vitest | 1649 | **1680** (+7 `chunkReload`, +3 `checkBundleSize`, +20 router "page routes load on demand", +1 PW4) |
| Playwright | 240 | **246** (+6 `route-splitting.spec.ts`); first run 244/246, see PD65 below |
| `test:csp` | 14 | 14 |
| Lint | 0 errors / 7 warnings | 0 / 7 |
| `check:bundle` | — | ok, 294.2 KB of 325 KB |

**PD65:** the first full Playwright run failed one test outside the change, `mobile-header.spec.ts` "admin at 1024px
and 200% text: no sideways scroll", in both themes (2 failures, 27 px each). It wasn't a flake: it failed every time on
the branch and passed every time on `main`, and a diagnostic showed the same 27 px on `main` once the page had settled.
I fixed the cause (PW4, above). After that, the mobile-header suite passed 96/96 (two repeats) and **the full Playwright
rerun passed 246/246**, with full Vitest at 1680/1680 and `test:csp` at 14/14. Nothing was pushed in any case. Both
failures are recorded here; for the watch list, the test is not flaky, it just used to measure too early.

New tests:
- `src/app/__tests__/chunkReload.test.ts`: reloads once, not twice within 10 s, again after 10 s, not when storage
  throws on read or write; the window listener.
- `scripts/__tests__/checkBundleSize.test.ts`: passes within budget, fails above it naming the chunk, budget and CI
  step order.
- `PlatformOverview.test.tsx`: each tool's text span can shrink and wrap (PW4).
- `router.test.tsx` "page routes load on demand": 18 routes lazy; only guards, layouts, AppRoot and redirects are
  eager; signed-in pages keep their ErrorBoundary.
- `e2e/route-splitting.spec.ts`: deep links to `/discover`, a track page and `/platform/moderation` as admin render
  their `h1` with no console error. The e2e run has no API, so SignalR's refused `/hubs/` negotiation is the only
  error filtered out.

The existing router tests already awaited their pages (`findBy…`, `waitFor`) and pass unchanged.

## Known gaps

- **What's left in the entry chunk (294 KB gzip):**
  - react-dom, react-router, zod (imported first by `app/zodConfig.ts`, CE1), RTK;
  - `@microsoft/signalr` and react-hook-form (the layouts' notification hub and `FeedbackDialog`);
  - `helpContent.ts` (63 K characters, through `HelpMenu` in the layouts).

  These are the next candidates if the budget needs to go down. The prompt kept the layouts eager.
- **A signed-in user at `/`** fetches the small Home chunk (1.7 KB gzip) before `IndexRedirect` sends them to their
  role home.
- **When the branches merge:** Part A and Part B both append rows at the end of the Decisions Log (DX1; PW1–PW3). The
  second to merge gets a one-line append conflict: keep both, in date order.
- **#55 touches `frontend/package.json`:** Part B adds a script line there too, so a small conflict is possible if #55
  merges first.

## Local verify

```bash
cd frontend
node node_modules/typescript/bin/tsc -b && node node_modules/vite/bin/vite.js build && node scripts/prerender-meta.ts
node scripts/check-bundle-size.mjs                      # ok: 294.2 KB gzip, budget 325 KB
node node_modules/vitest/vitest.mjs run src/app/__tests__ scripts/__tests__/checkBundleSize.test.ts
PLAYWRIGHT_PORT=5180 node node_modules/@playwright/test/cli.js test e2e/route-splitting.spec.ts
# Measurements (not committed): node ../.claude/skills/run-synthcrate-app/.run/pw-serve.mjs dist 4181, then
# node ../.claude/skills/run-synthcrate-app/.run/pw-perf.mjs http://localhost:4181 (API from start.sh)
```
