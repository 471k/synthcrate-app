# Overnight master prompt: Discover polish, shared track row, dev service worker (D24, 2026-12-02)

**Requester:** Phi ("give instructions for code about all of the following", chat, 2026-12-02 15:14) · **Origin:** the
Discover page audit Phi pasted into the Desktop chat (sections 0–8, critical issues 1–3, quick wins 1–9, longer-term
1–6). Every item of that audit is assigned below (§2), either to a phase or to "do not build blind". · **Facts** read by
Desktop from `main` at `33fbd2b` on 2026-12-02 around 15:30 (Europe/Paris). · **Mode:** fully autonomous, no user
present. Never stop to ask. A STOP skips that phase and anything that depends on it: record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); UX1/UX4/UX7 (public catalog
layout, `/discover` is the music browse page, one theme scope; 2026-11-28); D18 covers on rows (CV6); PD38 AI-only
store (2026-12-02).
**GitHub (README rule 10):** commit locally on the two branches below. **Don't push, open PRs or merge**: Phi hasn't
given the GitHub go-ahead for this run. Record "waiting for Phi's go-ahead" in the report. No direct push to `main`, no
force-push, no `--admin`. Never write a closing keyword followed by `#<number>`.

**Purpose.** (1) Stop the service worker from serving stale code in development, and stop it pinning un-hashed public
files in production. (2) Build the one shared track row that ui-reference §3 asks for (whole-row target, provenance
icon, overflow menu, length, date, genre, skeleton) and use it on all six catalog lists. (3) Bring `/discover` up to
the browse-listing standard: wide layout, aligned filters, result count, sort and per-page, filter chips, mobile
filter sheet, and filter-option errors. (4) Fix the public header nav (size, current page, targets, focus).

**Two branches, both from `main`:**
- `fix/dev-service-worker`: P1 only (dev tooling; no user surface).
- `feat/discover-polish`: P2–P6.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                             # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # both 33fbd2b, or a later docs-only commit
                                                               # (PD38 / TODO backlog spec): record it and go on
gh pr list --state open --json number                          # []
```
A dirty tree gets `chore: checkpoint before discover-polish` (never a stash). Run
`git config core.hooksPath .githooks` if it isn't set.

### 0.2 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, then in `frontend/`:
`corepack pnpm install --frozen-lockfile`, `pnpm exec tsc -b`, `pnpm lint`, `pnpm test`, Playwright both projects
(`PLAYWRIGHT_PORT=5098`). Red → record it and STOP the run. Last known green (handoff, 2026-12-02 02:07): unit 1984,
integration 434, Vitest 1507, Playwright 188.

### 0.3 Run report
`docs/claude/run-report-discover-polish-2026-12-02.md` (on `feat/discover-polish`): a checklist P1–P6 + Close, and
the §2 traceability table with a status column.

---

## 1. Facts (from `33fbd2b`; re-read on `main` before editing, live code wins)

| # | Fact | Where |
|---|---|---|
| F1 | The service worker is registered in **every** build: `if ("serviceWorker" in navigator) { window.addEventListener("load", () => { navigator.serviceWorker.register("/sw.js").catch(...) }) }`. | `frontend/src/main.tsx:49-57` |
| F2 | `sw.js` (`CACHE_NAME = "synthcrate-shell-v5"`): skips cross-origin, `/api/`, `/hubs/` and non-GET; network-first for navigations and `/manifest.json`; **cache-first for every other same-origin GET**, on the assumption that "Vite's built JS/CSS/asset filenames are content-hashed". In dev, `/src/**/*.tsx`, `/@vite/client` and `/node_modules/.vite/**` aren't hashed, so a tab keeps running whatever it cached first. In production, `public/` files (`/fonts/*.woff2`, `/icons/*.png`, `/icons.svg`, `/og-image.png`, `/favicon.svg`, `/user-manual/` assets) aren't hashed either and are cached forever. | `frontend/public/sw.js:5, 24-97`; `frontend/public/` |
| F3 | `sw.js` comments still describe the template: "Nominatim geocoding", "multi-tenant-sensitive", "a stale cached appointment list or client roster", "/platform/studios/abc". | `frontend/public/sw.js:27-39, 69` |
| F4 | nginx gives `/assets/` `Cache-Control: public, max-age=31536000, immutable` (Vite's hashed output) and `location /` `no-cache` (so `/sw.js` itself revalidates). | `frontend/nginx.conf.template:45-46, 227-228` |
| F5 | Playwright runs against the Vite **dev** server (`node node_modules/vite/bin/vite.js --port ${port}`). | `frontend/playwright.config.ts:57-61` |
| F6 | `DiscoverPage`: `PublicCatalogLayout` at the default `narrow` width (`max-w-3xl`); filters are `flex flex-wrap` with each `FilterSelect` `w-full page-md:w-56`; loading is `<p role="status">Loading tracks…</p>`; the list is `<ul className="divide-y rounded-md border" aria-label="Tracks">`; each row is `CoverArt` + a title `Link` (`font-medium`, `text-sm` from the `li`) + a `text-xs` creator/generator line. Only the title text and the creator name are targets. `genres` and `generators` errors are ignored (`genres.data?.genres ?? []`). | `frontend/src/features/public/components/DiscoverPage.tsx:31-48, 108-160` |
| F7 | The component comment still says "No artwork, BPM, key, play or price (ui-reference §16)"; covers have shipped since D18. | `DiscoverPage.tsx:50-56` |
| F8 | `Label` is `text-sm font-medium leading-none` (line-height 1). | `frontend/src/shared/components/ui/label.tsx:6-8` |
| F9 | `PublicCatalogLayout` widths: `narrow` = `max-w-3xl … space-y-4`, `wide` = `max-w-6xl … space-y-10`. | `frontend/src/features/public/components/PublicCatalogLayout.tsx:10-13` |
| F10 | `PublicPageHeader` links (Discover, Charts, Sign in, Sign up) are `<Link className="text-xs text-muted-foreground … px-3 py-2">`: 12 px, muted, no `aria-current`, no styled focus ring. Charts is `hidden sm:inline-flex` (risk-areas P8, deliberate). The avatar button is `h-8 w-8 … focus-visible:ring-2 focus-visible:ring-ring`. The wordmark is a 14 px `Wordmark` (UX6 placeholder). | `PublicPageHeader.tsx:81-93, 151-199`; `BrandMark` `:11-28` |
| F11 | The track row is hand-built on six surfaces: `DiscoverPage.tsx:147-160`, `ChartPage.tsx:119-139` (rank + `Movement`), `HomePage.tsx:55-84, 150-156` (`TrackLine`, `ChartList`), `PublicCreatorPage.tsx:102-113`, `PublicCatalogPages.tsx:57-70` (release: number, no cover, duration) and `:104-117` (genre). `formatDuration` is copied in `PublicCatalogPages.tsx:10` and `PublicTrackPage.tsx:10`. | as listed |
| F12 | `CoverArt` placeholder: `bg-muted text-muted-foreground/60` + `Disc3`, `aria-hidden` when no `releaseTitle`. **`--color-muted` and `--color-secondary` are the same value in both themes** (`#EBE5D9` light, `#2D2834` dark), so the audit's "bg-muted → bg-secondary" changes nothing. `--color-accent` is `#EEE7FA` / `#332A40`. | `shared/components/CoverArt.tsx:37-46`; `src/index.css:223-227, 255-259` |
| F13 | Every row surface except the release page uses `ChartTrackResponse(Guid Id, string Title, string Slug, string CreatorName, string? CreatorSlug, string? GeneratorName, string? CoverUrl = null)`, built by `ChartTracks.Map(Track t, IR2Service r2)` and, for charts, by a projection in `GetChartHandler` (`new ChartTrackResponse(r.Id, …, ReleaseCoverUrls.Of(r2, r.CoverKey))`). The record carries **two** `<summary>` lines (the first, "A track as it appears on a chart.", is stale). | `SynthCrate.Contracts/Responses/PlayResponses.cs:28-31`; `SynthCrate.Application/Charts/ChartQueries.cs:47-73, 101-118` |
| F14 | `Track` has `GenreId`, `DurationMs`, `PublishedAt` but **no `Genre` navigation property**. | `SynthCrate.Domain/Entities/Track.cs:35-41` |
| F15 | `GET /api/v1/tracks` → `GetPublicTrackListQuery(Page, PageSize, Genre, Generator, Vocals)`, ordered `PublishedAt desc, Id desc`; validator: page ≥ 1, pageSize 1–50, slugs ≤ 120, vocals a `VocalsMode`. Its AllowAnonymous Exceptions row lists `?page=&pageSize=&genre=&generator=&vocals=`. Other `ChartTracks.Map` callers: genre page (`SeoQueries.cs:122-129`), creator page (`:156-171`), staff picks (`ChartQueries.cs:105-118, 135-174`). The release page uses `PublicReleaseTrackResponse(Id, Title, Slug, DurationMs, GeneratorName)`. | `SynthCrate.API/Endpoints/CatalogEndpoints.cs:58-65`; `SynthCrate.Application/Seo/SeoQueries.cs:183-241`; `docs/claude/architecture.md:296` |
| F16 | Frontend row type `PublicCatalogTrack { id, title, slug, creatorName, creatorSlug, generatorName, coverUrl }`; `VOCALS_LABELS` = Instrumental "Instrumental (no vocals)", SyntheticVocals "AI-generated vocals", HumanVocals "Human vocals", MixedVocals "A mix of human and AI vocals". | `frontend/src/features/tracks/tracks.types.ts:285-290, 317-326, 343-358` |
| F17 | `ReportDialog({ targetType, targetId, targetTitle })` owns its own `open` state and renders its own `DialogTrigger` button ("Report", `data-tour="listener-report-button"`). Anyone can report, signed in or not. | `frontend/src/features/moderation/components/ReportDialog.tsx:60-105` |
| F18 | Installed UI primitives: `dropdown-menu` (no `DropdownMenuLabel` wrapper yet; Radix `DropdownMenu.Label` is in the installed package), `sheet`, `skeleton`, `field-hint`, `select`, `button`, `badge`. **No popover or tooltip** primitive and no `@radix-ui/react-popover` dependency. | `frontend/src/shared/components/ui/`; `frontend/package.json:18-33` |
| F19 | ui-reference §3 (shared `TrackRow` + `TrackTable`, columns, provenance icon + popover, overflow Report/Share/Copy link, "Play {title} by {creator}" naming, skeleton at final row height, mobile keeps the provenance icon and moves genre/date/length into the overflow), §11 (URL filter state, numbered pages), §15 (row popover says "Declared by the creator"), §16 and §18 (do-not-build list). | `docs/claude/ui-reference-2026-11-28.md:102-143, 269-283, 324-406` |
| F20 | Help today: `discover-browse` (`helpContent.ts:167-180`, manual `#discover-browse` at `user-manual/index.html:455`), `listener-charts` (`:505-530`), `listener-ai-labels` (`:366-381`), `listener-report-content` (`:568-586`); listener tour step 1 "Discover" (`tours/listenerTour.ts:7-11`). CI's `help-sync` job accepts `[skip-help-sync]` on a change with no user surface. | as listed; `.github/workflows/ci.yml:401-470` |
| F21 | Header reflow is guarded by `e2e/mobile-header.spec.ts` (widths, 390 px at large text, 200 % text) and `e2e/public-page-breakpoints.spec.ts` (`/discover` included). | as listed |

---

## 2. Audit traceability (every item, one home)

| Audit item | Handled in |
|---|---|
| §0 / critical 1: stale dev service worker; prod un-hashed `public/` files cached forever; template comments in `sw.js` | **P1** |
| §1 filter row vs list misaligned (866 vs 906) | P4.2 |
| §1 list box looks like a fourth input | P3.1 (no outer border) |
| §1 cover placeholder 1.25:1 | P3.6 (the audit's `bg-secondary` fix is a no-op, F12; measure and decide) |
| §1 type scale (title = select text) | P3.1 (DP10) |
| §1 header nav 12 px muted | P5 |
| §1 filter labels `line-height` 14 px | P4.2 (`leading-5` on the filter labels) |
| §1 wordmark | Do not build (§18, logo) |
| §2 hierarchy, grouping, width, balance, mobile filters | P4.1–P4.6 |
| §3 length, release date, genre in the row | P2 + P3 |
| §3 sort (Newest, Oldest, A–Z) | P2.3 + P4.3; **Most played: do not build** |
| §3 result count | P4.4 |
| §3 provenance icon + popover | P3.3 |
| §3 row actions: share, copy link, report | P3.4; **queue: do not build** (no player) |
| §3 play/preview, search, BPM/key/version, price | Do not build (§9) |
| §3 loading state below spec | P3.5 + P4.5 |
| §3 filter options fail silently | P4.6 |
| §4 / critical 3 / quick win 1: dead row space, 18 px target | P3.2 |
| §4 "All" looks the same as a filter; chips | P4.4 |
| §4 copy describes controls (UX8 placeholder) | Do not touch (Marketing) |
| §4 "Made with" helper | P4.2 |
| §4 "Discover" sets the wrong expectation | Do not build: naming is Marketing's, curated sections are a product decision (§9) |
| §5 targets, current page, focus | P3.2, P5 |
| §6 hand-built rows (root fix) | P3 (shared `TrackRow` on all six surfaces) |
| §6 header targets vs 44 px elsewhere | P5 |
| §6 / quick win 9: "No artwork" comment | P4.7 |
| §7 test data "EF10 check track" | Not code. Note only (§9) |
| §7 vocals labels jargon | Verified: live labels are already plain (F16). No change; recorded |
| §8 no skeleton (layout shift) | P3.5 |
| Longer-term 1 shared TrackRow with provenance, overflow, play slot | P3 (play slot: comment only, §9) |
| Longer-term 2 wide dense table, mobile sheet | P4.1, P4.5 |
| Longer-term 3 sort + per-page, then search | P2.3, P4.3; search: §9 |
| Longer-term 4 curated sections / rename | §9 |
| Longer-term 5 player + previews | §9 |
| Longer-term 6 type scale in the design system | P3.1 + P6 (frontend.md) |

---

## 3. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| DP1 | **The service worker registers only in production builds** (`import.meta.env.PROD`). In development the app unregisters any existing registration for its origin and deletes every `synthcrate-shell-*` cache; if the page was controlled by a worker, it reloads once (guarded by a `sessionStorage` flag) so the tab stops running cached code. | Desktop spec (D24) | P1 |
| DP2 | **Cache-first only for `/assets/`** (Vite's hashed output, F4). Every other same-origin GET that isn't `/api/` or `/hubs/` goes network-first with a cache fallback for offline. `CACHE_NAME` → `synthcrate-shell-v6` (the byte change also makes browsers that already run v5 in dev install v6, whose `activate` deletes v5, so the fix reaches them without manual steps). | Desktop spec (D24) | P1 |
| DP3 | **Row payload gains `DurationMs`, `PublishedAt`, `GenreName`, `GenreSlug`, `VocalsMode`**, appended to `ChartTrackResponse` as optional parameters with `null` defaults. Genre names come from **one lookup query per response** for the page's genre ids. No `Track.Genre` navigation, no migration. | Desktop spec (D24) | P2 |
| DP4 | **`GET /api/v1/tracks` gains `sort` = `newest` (default) \| `oldest` \| `title`**, each with `Id` as the tie-break. "Most played" isn't built (§9). | Desktop spec (D24) | P2 |
| DP5 | **One shared `TrackRow` + `TrackList`** serves Discover, charts, genre, creator, release and home. The title link is stretched over the row (whole-row target); the creator link, genre link, provenance button and overflow button sit above it (`relative z-10`). The row gets a hover highlight and a focus-within ring. | Desktop spec (D24), ui-reference §3 | P3 |
| DP6 | **Provenance in rows is a compact icon toggletip built from existing primitives** (button + panel, Escape and outside-click close). No new package. Panel text: "Made with {generator}", the vocals label, "Declared by the creator", and a link "How this track was made" to the track page. | Desktop spec (D24), ui-reference §15 | P3 |
| DP7 | **Row overflow menu:** "Share…" (only where `navigator.share` exists), "Copy link" (absolute `SITE_URL/track/{slug}`, toast "Link copied"), "Report…" (the existing `ReportDialog`, made controllable). No play, queue or price items. | Desktop spec (D24) | P3 |
| DP8 | **`/discover` uses the wide layout.** Table columns at `page-lg` and up; filters in a bottom sheet below `page-md`; result count; removable filter chips; `sort` and `perPage` (20 \| 50) in the URL; a non-default `sort` or `perPage` is `noindex,follow` like a filter, with an unchanged canonical. | Desktop spec (D24), ui-reference §11 | P4 |
| DP9 | **Public header nav:** 14 px, foreground plus `aria-current="page"` for the current section, muted for the rest, 44 px targets, the same focus ring as the avatar. The avatar keeps its 32 px circle inside a 44 px button. Wordmark unchanged. | Desktop spec (D24) | P5 |
| DP10 | **Row type:** title 16 px semibold (`text-base font-semibold`), meta 12 px (`text-xs`). Recorded in `frontend.md` as the catalog-list scale. | Desktop spec (D24) | P3 |
| DP11 | **Skeleton rows at the final row height** replace the "Loading…" lines on Discover, charts and the home page's lists. Genre, creator and release pages keep their page-level loading line (the whole page waits on one read). | Desktop spec (D24), ui-reference §3 States | P3, P4 |
| DP12 | **Placeholder cover tone:** change it only if a measured alternative is clearly more visible in both themes (§P3.6). Otherwise keep it and record the numbers. | Desktop spec (D24) | P3 |

**Open (flag, never guess):** whether the filter `Label` fix (`leading-5`) should become the global `Label` default
(it touches every form; this run fixes only Discover's labels and records it); whether to add
`@radix-ui/react-popover` later for the toggletip (not added; DP6).

---

## 4. Do not touch

| What | Why |
|---|---|
| Discover lede and description text, `ROUTE_META["/discover"]` | Placeholder copy owned by Marketing (UX8). Only the code comment changes. |
| The page name "Discover", nav order, curated sections | Naming is Marketing's; curated sections are a product decision (§9). |
| `Wordmark`, `BrandMark` monogram rule | §18: real logo pending. |
| Charts link hidden below `sm` | Risk-areas P8, deliberate. |
| Chart ranking, eligibility, play ingestion (`Plays:IngestionEnabled`) | No change; "Most played" isn't built. |
| `ProvenanceBadge`, `ProvenancePanel` on the track page; `AiDetectionPanel` | Track page stays as is; rows get the compact form only. |
| SEO payloads, JSON-LD, crawler shell, sitemap, embeds | Unchanged; row fields are additive to JSON responses only. |
| Billing formatters (`BillingPage.formatDate`) and every dormant module | Billing and Subscriptions, PromoCodes, Referrals and payment plumbing stay off. |
| nginx config, CSP (D20/D21 work), `index.html` | Out of scope; D21 handles CSP. |
| `main` directly, force-push, PRs, merges, `chore/extraction`, commit `c2508a9` | README rule 10; public repo; no go-ahead for this run. |
| CD | Disabled (`docs/infra/cd.yml.inherited`). |

## 5. Constraints (restated)
- No new npm or NuGet packages (none are needed; if one turns out to be, STOP that step and flag it).
- RTK Query for all data. No `useEffect` for data fetching. Approved `useEffect` uses here: DOM event listeners only
  (the toggletip's outside-click and Escape, the same pattern as `AuthenticatedNav`, `PublicPageHeader.tsx:44-62`) and
  the dev service-worker cleanup at startup (a browser API, not data).
- TypeScript strict, no `any`. Explicit C# types, no `var` for non-obvious types.
- MediatR + FluentValidation, a validator on every endpoint, no logic in endpoints.
- Every endpoint keeps `.RequireAuthorization("<Policy>")` or its AllowAnonymous Exceptions row. No new endpoint: the
  `sort` parameter changes an existing anonymous read, so update that row's text in the same commit.
- `OwnershipGuard` + 404 integration test on owned writes and non-public reads: **none are touched** (public reads only,
  through `CatalogVisibility.WherePubliclyVisible()`).
- Never log PII. No IPs in clear. No secrets in source. Serilog structured logs only. No `console.log` in production
  paths.
- `frontend.md` wins on visuals: DM Sans 400/500/600, 3 px radius, `page-*` breakpoints for page layout, shadcn first,
  no inline styles. 44/46 px are project targets; never call them WCAG in comments, PRs or test names.
- Tests ship with every change. Build and run the relevant tests after each phase; never stack a phase on red.

**Gotchas from earlier runs:** after switching branches run `corepack pnpm install --frozen-lockfile` in `frontend/`.
Adding optional trailing parameters to a positional record compiles but can shift positional arguments in callers:
grep every `new ChartTrackResponse(` after P2. Windows-green isn't Linux-green for `Uri` parsing (no URI parsing is
planned here). There's no `jq` in Git Bash.

---

## P1. Service worker: production only, hashed-only cache-first (DP1, DP2) — branch `fix/dev-service-worker`

`git checkout main && git pull --ff-only && git checkout -b fix/dev-service-worker`

1. **New module `frontend/src/app/serviceWorker.ts`:**
   ```ts
   export const SW_CACHE_PREFIX = "synthcrate-shell-";
   export interface ServiceWorkerEnv { prod: boolean }
   export function setUpServiceWorker(env: ServiceWorkerEnv, deps?: {
     nav?: Navigator; caches?: CacheStorage; win?: Window; session?: Storage;
   }): Promise<void>
   ```
   - `prod` → on `load`, `register("/sw.js")`. Keep the existing `.catch` that reports the failure (this run doesn't
     change it).
   - not `prod` → `getRegistrations()`, `unregister()` each; `caches.keys()`, delete each key starting with
     `SW_CACHE_PREFIX`; if `navigator.serviceWorker.controller` was non-null and `sessionStorage["sc-sw-dev-cleanup"]`
     isn't set, set it and `location.reload()` once.
   - Does nothing when `"serviceWorker" in navigator` is false.
2. **`main.tsx:49-57`** becomes one call: `void setUpServiceWorker({ prod: import.meta.env.PROD });`. Update the
   comment (installable PWA in production builds only; why: F2).
3. **`public/sw.js`:**
   - `CACHE_NAME = "synthcrate-shell-v6"`; update the top comment ("bump on any change").
   - Keep: cross-origin skip, `/api/` and `/hubs/` skip, non-GET skip, network-first for navigations and
     `/manifest.json` with the `caches.match("/")` fallback.
   - **New rule:** cache-first only when `url.pathname.startsWith("/assets/")`. Every other same-origin GET:
     network-first (put a clone in the cache when `response.ok`), falling back to `caches.match(event.request)` when
     offline. If that misses, let it fail (`Response.error()`), never `respondWith(undefined)`.
   - Rewrite the stale comments (F3) in SynthCrate terms: "cross-origin requests (R2 images, Google sign-in)"; "API
     data is per-user and changes constantly; a stale catalog or account response is worse than an error"; the
     navigation example becomes `/track/some-slug`.
4. **Docs:** `docs/claude/frontend.md` gets a short "Service worker" section: production only (DP1), which requests
   use which strategy (DP2), bump `CACHE_NAME` on any change, and how to clear it by hand (DevTools → Application →
   Service workers → Unregister, then Storage → Clear site data).

**Tests.**
- Vitest `src/app/__tests__/serviceWorker.test.ts` (fake `navigator.serviceWorker`, `caches`, `sessionStorage`):
  prod registers on `load` and doesn't unregister; dev unregisters every registration and deletes only
  `synthcrate-shell-*` keys (a foreign key survives); dev reloads once when controlled and not again on the next call;
  no `serviceWorker` in navigator → no throw.
- Vitest `src/app/__tests__/swRouting.test.ts` (`// @vitest-environment node`): read `public/sw.js`, run it in
  `node:vm` with a fake `self` (capture the `fetch` listener), `caches`, `fetch`. Assert: `/assets/index-abc.js` →
  served from the cache without calling `fetch` when cached; `/src/main.tsx`, `/fonts/dm-sans-400.woff2`,
  `/icons/icon-192.png`, `/og-image.png` → `fetch` is called even when a cached copy exists, and the cached copy is
  returned when `fetch` rejects; `/api/v1/tracks`, `/hubs/x`, a POST and a cross-origin URL → no `respondWith`;
  activate deletes `synthcrate-shell-v5`.
- Playwright (dev server, F5) in an existing public spec: after loading `/discover`,
  `navigator.serviceWorker.getRegistrations()` resolves to `[]`.
- Optional, record if run: `pnpm build && pnpm preview`, then check headed that `/sw.js` registers and that `/assets/*`
  is served "(ServiceWorker)" while `/fonts/*` revalidates.

**Help:** no Help change (no user surface). Commit with `[skip-help-sync]` in the body.
**Benchmark:** frameworks register their workers only in production builds and keep dev uncached (SvelteKit bundles the
worker only for production; the CRA/Vite templates guard `register()` with a production check). Immutable caching
belongs to content-hashed URLs only.
**Commits:** `fix(app): register the service worker only in production builds` and
`fix(app): cache only hashed assets cache-first in the service worker`.
**Done when:** build, `tsc -b`, lint, Vitest and Playwright are green on this branch.

---

## P2. Row payload and sort (DP3, DP4) — branch `feat/discover-polish`

`git checkout main && git pull --ff-only && git checkout -b feat/discover-polish`

1. **Contract** (`PlayResponses.cs:28-31`): delete the stale first `<summary>` line and append
   `int? DurationMs = null, DateTime? PublishedAt = null, string? GenreName = null, string? GenreSlug = null,
   string? VocalsMode = null`. Document each in the `<summary>`.
2. **Genre lookup:** `Application/Catalog/GenreLookup.cs`, `internal static class GenreLookup` with
   `Task<IReadOnlyDictionary<Guid, (string Name, string Slug)>> ForAsync(IAppDbContext db, IEnumerable<Guid?> ids,
   CancellationToken ct)`: one `AsNoTracking` query over the distinct non-null ids.
   `ChartTracks.Map(Track t, IR2Service r2, IReadOnlyDictionary<Guid, (string Name, string Slug)> genres)` fills the new
   fields (`VocalsMode` = `t.Provenance?.VocalsMode.ToString()`). Update every caller (F15): genre page, creator page,
   track list, staff picks (both handlers). In `GetChartHandler`'s projection add `x.Track.GenreId`,
   `x.Track.DurationMs`, `x.Track.PublishedAt` and the vocals mode, then look the genres up once after the query. After
   the change, grep `new ChartTrackResponse(` and check every argument lands in the right slot.
3. **Sort:** `GetPublicTrackListQuery(int Page, int PageSize, string? Genre, string? Generator, string? Vocals,
   string? Sort = null)`; handler: `newest` (or null) → `PublishedAt desc, Id desc` (today's order); `oldest` →
   `PublishedAt asc, Id asc`; `title` → `Title asc, Id asc`. Validator:
   `RuleFor(x => x.Sort).Must(s => s is null or "newest" or "oldest" or "title").WithMessage("Unknown sort.")`
   (case-sensitive, lower case). Endpoint (`CatalogEndpoints.cs:62-65`): add `string? sort = null` and pass it through.
4. **Docs in the same commit:** `architecture.md` AllowAnonymous Exceptions row (line 296):
   `GET /api/v1/tracks?page=&pageSize=&genre=&generator=&vocals=&sort=`, plus "`sort` is newest (default), oldest or
   title (validator)". Feature Module Map Catalog row: "(D24: sort)".

**Tests.**
- Unit (`tests/SynthCrate.UnitTests/Seo/SeoTests.cs`): validator accepts null/newest/oldest/title, rejects `Newest`,
  `plays`, `x`.
- Integration (new `tests/SynthCrate.IntegrationTests/Endpoints/PublicTrackRowPayloadTests.cs`, following
  `ReleaseCoverPublicPayloadTests`): the list, genre page, creator page, current chart and staff-pick responses carry
  `durationMs`, `publishedAt`, `genreName`, `genreSlug`, `vocalsMode` for a track with all of them; nulls for a track
  with no genre or provenance; a child-genre track shows its own genre's name. Extend
  `PublicTrackBrowseEndpointTests`: each sort's order (with a tie on `PublishedAt` broken by id); `sort=bogus` → 400;
  sort combined with filters; a taken-down track is still absent under every sort.
- A query-count check isn't required. Record in the report that each response runs one extra genre query.

**Help:** no Help change in this phase (the UI in P3/P4 carries it).
**Benchmark:** Beatport's track lists show Title/Artists, Label/Remixers, Genre/BPM & Key and Released columns, with a
release-date sort; Traxsource shows length in the title cell (ui-reference §3, captured 2026-11-28; Beatport Top 100
re-checked 2026-12-02).
**Commit:** `feat(catalog): add length, release date, genre and vocals to track rows, and sort to the browse list`.

---

## P3. Shared `TrackRow` and `TrackList` (DP5–DP7, DP10–DP12)

New files in `frontend/src/features/tracks/components/catalog/`: `TrackRow.tsx`, `TrackList.tsx`,
`TrackRowSkeleton.tsx`, `RowProvenance.tsx`, `TrackRowActions.tsx`, and `frontend/src/shared/utils/catalogFormat.ts`
(`formatDuration(ms)` moved from the two copies in F11, which are deleted; `formatReleaseDate(iso)` as
`toLocaleDateString("en-GB", { day: "numeric", month: "short", year: "numeric" })`).

**Types:** extend `PublicCatalogTrack` with `durationMs: number | null; publishedAt: string | null;
genreName: string | null; genreSlug: string | null; vocalsMode: VocalsMode | null`. Update MSW handlers and fixtures.

**1. `TrackList`** — `<ul aria-label={label} className="divide-y divide-border/50">` (no outer border, no rounded box).
Props: `label`, `variant: "table" | "compact"`, `children`. In `table` at `page-lg` and up, renders an `aria-hidden`
header row (Title, Genre, Released, Length) on the same grid as the rows. Each row's cells carry their meaning for
screen readers as `sr-only` prefixes ("Genre: ", "Released ", "Length ").
**`TrackRow`** props:
```ts
{ track: PublicCatalogTrack | ReleaseRowTrack; variant: "table" | "compact";
  leading?: ReactNode;          // rank + movement (charts), track number (release)
  showCover?: boolean;          // default true; false on the release page
  showCreator?: boolean }       // default true; false on creator and release pages
```
(`ReleaseRowTrack` = the release page's track shape, with the absent fields optional.) Layout: `relative flex
min-h-14 items-center gap-3 px-3 py-2 hover:bg-muted/40 focus-within:ring-2 focus-within:ring-ring` →
`leading` → `CoverArt size="sm"` → `RowProvenance` → title block (title `text-base font-semibold truncate`, creator
`text-xs text-muted-foreground truncate`) → at `page-lg`, `table` only: genre (link to `/genre/{slug}` when present,
`relative z-10`), date (`tabular-nums`), length (`tabular-nums`). A column shows only where the field exists (ui-reference
§3: never render empty BPM/key/price columns) → `TrackRowActions`. Target: 11–12 rows in a 900 px desktop viewport
(row ≈ 56 px).
**2. Whole-row target (DP5):** the title `Link` gets
`after:absolute after:inset-0 after:content-[''] focus-visible:outline-none` (the row's `focus-within` ring shows
focus). The creator link, genre link, provenance button and actions button get `relative z-10`. Accessible name of the
row link = the title only. Text selection on the title is lost under the overlay: accepted, recorded.
**3. `RowProvenance` (DP6):** renders nothing when `generatorName` is null. Button: 44×44 hit area, 16 px icon (lucide
`Sparkles`), `aria-label={`How ${title} was made`}`, `aria-expanded`, `aria-controls`. The panel (`role="group"`,
`aria-label="How this track was made"`) is absolutely positioned under the button, `z-[150]`, `bg-popover border
shadow`. Contents: "Made with {generatorName}", the `VOCALS_LABELS` entry when `vocalsMode` is set, "Declared by the
creator", and a link "How this track was made" to `/track/{slug}`. Escape and outside-click close it and return focus
to the button; Tab moves into the link. Stays visible on mobile rows (Traxsource pattern).
**4. `TrackRowActions` (DP7):** `DropdownMenu`; trigger: ghost icon button 44×44, `MoreHorizontal`,
`aria-label={`More actions for ${title}`}`. Items: "Share…" only when `typeof navigator.share === "function"`
(`{ title, url }`; ignore `AbortError`); "Copy link" (`navigator.clipboard.writeText(`${SITE_URL}/track/${slug}`)`,
toast "Link copied", on failure toast "Couldn't copy the link"); separator; "Report…" opens `ReportDialog` for
`targetType="Track"`. Below `page-lg` (or always in `compact`), the menu starts with a `DropdownMenuLabel` block
showing genre, release date and length (add the shadcn `DropdownMenuLabel` wrapper to `dropdown-menu.tsx`). No play,
queue or price item. Leave one comment pointing to ui-reference §13 for the future play overlay.
**`ReportDialog` change:** optional `open?: boolean; onOpenChange?: (open: boolean) => void; showTrigger?: boolean`
(default `true`, so the track page and its tour anchor stay as they are). Controlled when `open` is given.
**5. `TrackRowSkeleton`** — `rows` prop; same grid and `min-h-14` as a real row; `Skeleton` blocks for cover, title,
meta and the `page-lg` columns; the list wrapper has `role="status" aria-label="Loading tracks"` and the blocks are
`aria-hidden`.
**6. Placeholder cover (DP12):** measure the tile against the canvas and the card in both themes for `bg-muted`
(today), `bg-accent`, and `bg-muted` plus a `border`. Use the measuring scripts already in `frontend/scripts/`
(`measure-rendered-contrast.ts` or `check-contrast.ts`). Adopt an alternative only if it beats today's ratio in both
themes; also try the icon at `text-muted-foreground` (no `/60`). Record every number in the run report. The tile
stays decorative (`aria-hidden`).
**7. Adopt on all six surfaces (F11):** Discover (`table`), `ChartPage` (`table`, `leading` = rank + `Movement`,
staff picks without movement, skeleton for loading), genre page (`table`), creator page (`table`, `showCreator={false}`),
release page (`table`, `leading` = number, `showCover={false}`, `showCreator={false}`), home page (`compact` in the
existing two-column grid; `ChartList` and `TrackLine` deleted; skeletons in `HomeSection` replace "Loading {heading}…").

**Tests (Vitest).** `TrackRow`: the row link is named by the title only; creator, genre, provenance and actions are
separate tab stops in that order; clicking the row's empty area navigates (fire a click on the stretched element);
clicking the creator link goes to the creator; a column with no data isn't rendered; `leading`, `showCover` and
`showCreator` work. `RowProvenance`: opens and closes on click, Escape and outside click; focus returns; vocals line only
when set; nothing renders without a generator. `TrackRowActions`: Share hidden without `navigator.share`; copy writes
the absolute URL and toasts; Report opens the dialog titled with the track; the info block appears in compact.
`TrackRowSkeleton`: has a status role and matches the row height class. Update every page test touched by the swap;
never weaken an assertion to get green (a removed test needs its subject gone, recorded).
**Playwright:** in `accessibility.spec.ts`, axe passes on `/discover`, a chart, a genre, a creator and a release page
with rows, the provenance panel open and the actions menu open. A new check: at 1280×900, `/discover` with 20 mocked
tracks shows at least 11 rows above the fold. At 360 px: no sideways scroll, and the provenance button and actions
button each measure ≥ 44×44.

**Help:** P6. **Benchmark:** Beatport and Traxsource rows (ui-reference §3): 40–52 px artwork, overflow menu, Traxsource's
origin icon with a popover on every row including mobile. Whole-row targets use the stretched-link pattern, which keeps
one primary link plus separate secondary controls (Chrome's card guidance:
<https://developer.chrome.com/docs/modern-web-guidance/guides/ui-components/card>). WCAG 2.2 2.5.8 sets the floor at
24×24 CSS px (<https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html>); the 44 px here is the project
target.
**Commits:** `feat(tracks): shared track row with whole-row link, provenance icon and actions menu`, then
`refactor(public): use the shared track row on every catalog list`.

---

## P4. `/discover` (DP8, DP11)

1. **Layout:** `<PublicCatalogLayout width="wide">`. Wrap the page in one `div` with its own spacing instead of the
   layout's `space-y-10`: header → controls 16 px, controls → result line 24 px, result line → list 8 px.
2. **Filter bar** (`role="group" aria-label="Filters"`, unchanged): `page-md` and up a grid
   `grid-cols-[repeat(3,minmax(0,1fr))_minmax(10rem,auto)]` spanning the full content width (Genre, Made with, Vocals,
   Sort). Its right edge lines up with the list's (check: same x ± 1 px at 1280 and 1920 in Playwright). `FilterSelect`
   drops `page-md:w-56`; labels get `className="leading-5"` (F8). "Made with" gets
   `<FieldHint id="discover-generator-hint">The AI tool the creator used.</FieldHint>`, linked with
   `aria-describedby`. A select with a value gets `data-active` styling: `border-primary` and the value in `font-medium`.
3. **Sort and per page:** Sort select (Newest first / Oldest first / Title A–Z → `sort` = absent / `oldest` / `title`).
   "Per page" select (20 / 50 → `perPage` absent / `50`) next to the pagination. Both live in the URL; changing either
   resets `page`. `useDocumentMeta`: `robots: "noindex,follow"` when filtered **or** `sort` is set **or** `perPage` is
   set; canonical unchanged. Unknown `sort`/`perPage` values in the URL fall back to the defaults (no request with a
   bad value).
4. **Result line and chips** (between controls and list): `<p aria-live="polite">` with "1 track" / "{n} tracks"
   (`Intl.NumberFormat("en-GB")`), or "{n} tracks match" when filtered. Then one removable chip per active filter
   ("Genre: House", "Made with: Suno", "Vocals: Instrumental (no vocals)"): a 44 px-tall button,
   `aria-label="Remove filter Genre: House"`, `X` icon, plus "Clear all" when 2 or more chips are shown. The existing
   "Clear filters" button next to the selects goes away (the chips replace it). The empty and 404 states keep their
   "Clear filters" action.
5. **Mobile (below `page-md`):** the selects collapse into one "Filters" button (`min-h-11`, label "Filters" or
   "Filters ({n})") opening a bottom `Sheet` titled "Filter tracks" with the three selects, Sort and a "Show {n}
   tracks" close button. The chips and the result line stay on the page. Loading: `TrackRowSkeleton rows={8}`
   replaces "Loading tracks…".
6. **Filter-option errors (F6):** when `genres.isError` or `generators.isError`, that select is disabled and shows
   below it: "Couldn't load genres." / "Couldn't load generators." with a "Try again" link-button (`refetch`,
   `min-h-11`). While loading, the select shows "Loading…" disabled. Tracks still load.
7. **Comment fix (F7):** replace "No artwork, BPM, key, play or price (ui-reference §16)." with "Rows show the release
   cover, length, release date and genre (D18, D24). No BPM, key, play or price yet (ui-reference §16)." Mention
   `sort` and `perPage` in the URL-state sentence.

**Tests.** Vitest (`DiscoverPage.test.tsx`): wide layout class present; count wording (0 is the empty state, 1, n,
filtered); chips render per filter, removing one updates the URL and resets the page, "Clear all" clears; sort and
perPage write the URL and reset the page; `noindex` for sort/perPage; bad `sort` falls back; genre or generator list
errors show the message and retry; the "Made with" hint is wired; skeleton while loading; mobile sheet opens, applies a
filter, shows the count. Playwright: filter row and list right edges align at 1280 and 1920; at 360 px the page shows the
Filters button (not three selects) and no sideways scroll; `public-page-breakpoints.spec.ts` and `mobile-header.spec.ts`
stay green.
**Help:** P6. **Benchmark:** Beatport's genre Tracks tab (sort, release date, BPM/key filters, numbered pages) and
Traxsource's Just Added (per page 10/20/30, date ranges, numbered pages), ui-reference §11. Generator and vocals filters
remain SynthCrate's stand-in for BPM/key (deliberate divergence, UX4).
**Commit:** `feat(public): widen Discover, add sort, per page, result count, filter chips and a mobile filter sheet`.

---

## P5. Public header nav (DP9)

1. Discover and Charts become `NavLink`s: `inline-flex min-h-11 items-center rounded-md px-3 text-sm`, active →
   `text-foreground font-medium` plus `aria-current="page"` (NavLink sets it; Charts is active for any `/charts/*`),
   inactive → `text-muted-foreground hover:text-foreground hover:bg-muted/40`. Every header link (including Sign in,
   Sign up, For creators) gets `focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring`.
2. Sign in, Sign up and For creators: `text-sm`, `min-h-11`, same padding.
3. Avatar (`AuthenticatedNav`): the button becomes `h-11 w-11` with the 32 px initials circle inside it (visual
   unchanged), keeping its ring.
4. **Reflow:** if `mobile-header.spec.ts` (320/360 px, 390 px at large text, 200 % text) fails with 14 px text, use
   `text-xs min-[400px]:text-sm` on the header links (the same 400 px break the wordmark already uses) and record it.
   Never hide a link to make it fit.

**Tests.** Vitest (`PublicPageHeader` tests): `aria-current="page"` on Discover at `/discover` and on Charts at
`/charts/hype`; none elsewhere; links have the focus classes; avatar button is 44 px. Playwright: header links measure
≥ 44 px tall; the mobile-header specs pass.
**Help:** no Help change (link names and places unchanged).
**Benchmark:** catalog stores show the current section in the primary nav. The rest of SynthCrate already uses 44 px
targets (`min-h-11`).
**Commit:** `fix(public): header nav size, current page, focus ring and 44 px targets`.

---

## P6. Help, tour and docs (every user-visible change above)

**`helpContent.ts`**
- `discover-browse`: summary "Discover lists every track on SynthCrate. Filter it by genre, by the AI that made it or
  by its vocals, and sort it by newest, oldest or title." Steps:
  1. "Open Discover. You don't need an account."
  2. "Use Genre, Made with and Vocals to narrow the list, and Sort to change the order. On a phone, choose \"Filters\".
     Each filter you set shows above the list; select it to remove it, or choose \"Clear all\"."
  3. "Select anywhere on a track's row to open its page. The creator's name opens their page."
  4. "The small AI icon before a title shows how the track was made. \"More actions\" (…) lets you share the track,
     copy its link or report it."
  5. "Use the page numbers at the bottom for more tracks, and \"Per page\" to show 20 or 50 at a time."
  Add keywords "sort", "oldest", "a-z", "per page", "share", "copy link".
- `listener-charts` step 3: "Each row shows the rank, the movement since last week (an arrow up or down, or \"New\"),
  the release cover, the track and its creator, and on wide screens its genre, release date and length. Select
  anywhere on a row to open the track's page."
- `listener-ai-labels`: new first step "In any list of tracks, the small AI icon before a title opens a short summary:
  the AI generator, the vocals, and that the creator declared it." Existing steps follow.
- `listener-report-content`: new tip "You can also report from any list: choose \"More actions\" (…) on the track's
  row, then \"Report\"." Summary unchanged.

**`frontend/public/user-manual/index.html`:** mirror the same four changes in `#discover-browse`, `#listener-charts`,
`#listener-ai-labels`, `#listener-report-content` (same wording, HTML-escaped as the file does).

**Tour:** `tours/listenerTour.ts` step 1 body: "Browse every track here. Filter by genre, the AI that made it or vocals,
and sort by newest, oldest or title." No new step (the row actions are discoverable and covered by Help). Creator,
admin and label-manager tours: no change.

**Docs:** `frontend.md` "Public catalog layout": `/discover` uses `width="wide"` (D24); new "Track lists" paragraph
(shared `TrackRow`/`TrackList`, variants, the stretched-link rule, row type scale DP10, skeleton rule DP11).
`ui-reference-2026-11-28.md`: §1 and §3 status lines updated (shared row built; artwork, length, date, genre and the
provenance icon are live), §16 "Release cover in public payloads" row marked done (D18). Don't rewrite other sections.
`architecture.md` Decisions Log: DP1–DP12 (date 2026-12-02, "Desktop spec (D24), on Phi's request in chat"), plus one
row per decision Code takes during the run.

**Commit:** `docs(help): Discover sort, filters, row actions and provenance icon` (Help files + tour), and
`docs(claude): record D24 decisions and the shared track row`.

---

## 7. Final self-check (both branches)
- Clean build; unit, integration, Vitest and Playwright (both projects) green; `dotnet format --verify-no-changes`;
  `tsc -b`; lint.
- `git diff main --stat` touches nothing in §4. No new packages (`package.json`, lockfile and `.csproj` unchanged
  except as recorded).
- No PII or `console.log` added; no secrets.
- Help: `helpContent.ts`, the user manual and the listener tour updated on `feat/discover-polish`; P1 carries
  `[skip-help-sync]`.
- The §2 table in the run report has a status for every row.

## 8. Final deliverables
1. Branches `fix/dev-service-worker` and `feat/discover-polish`, local, not pushed, with the commits named in each
   phase (scope = feature folder).
2. `docs/claude/run-report-discover-polish-2026-12-02.md`: what was built, deviations, open decisions, test counts,
   Help surfaces, the DP12 contrast numbers, the header reflow outcome, known gaps, local verify commands. Copy this
   prompt to `docs/claude/overnight-prompt-discover-polish-2026-12-02.md`.
3. Decisions Log rows DP1–DP12 (+ any taken in the run).
4. `claude-shared\handoffs\code-report-discover-polish-2026-12-02.md` (README index row in it, verbatim for Desktop),
   a refreshed `handoff-2026-11-30.md`, and one `log.md` line per file.
5. "Waiting for Phi's go-ahead" for push and PRs (suggested order: P1 branch first, it's independent and small).

---

## 9. Do not build blind (spec only, until a human decides)

| Item | Why / blocked on |
|---|---|
| Play overlay on the cover, play button, queue action, persistent player | No preview renditions or playback endpoint (F12, ui-reference §13). |
| "Most played" sort | Play ingestion is off by default (`Plays:IngestionEnabled`) and its load test hasn't run; a raw-count sort is a new fraud surface (dedupe and velocity rules belong to charts). Needs a decision on which count, and whether it's public. |
| Catalog search (in-list or global) | ui-reference §12: engine, indexing, anonymous rate limits and leak rules undecided. |
| BPM, key, version / mix name columns and filters | No data (§16); detection vs declaration undecided. |
| Price, cart, buy | Monetization dormant (§0.6). |
| Renaming "Discover", or curated sections above the list (New this week, Staff picks, per-genre rows) | Naming is Marketing's; curation is a product decision. The data for curated rows exists (staff picks, genre lists): spec them when Phi chooses. |
| Genre-tinted generated covers | A visual design choice; DP12 only tunes the placeholder tone. |
| Real logo / wordmark weight | §18 (UX6 placeholder). |
| Final Discover copy | Marketing (UX8). |
| Fully-AI / AI-assisted label in the row popover | F15; the popover leaves room for one short label. |
| `@radix-ui/react-popover` | New package; DP6 uses existing primitives. |
| Global `Label` line-height change | Touches every form; flagged, not done. |
| Deleting the "EF10 check" test data | Local data, not code; Phi can delete it with the D19 creator UI. |
