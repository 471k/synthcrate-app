# Run report: Discover polish, shared track row, dev service worker (D24, 2026-12-02)

Prompt: `docs/claude/overnight-prompt-discover-polish-2026-12-02.md` (Desktop's D24, written from the Discover audit Phi
pasted into the Desktop chat). Run by Claude Code on 2026-12-02, autonomously. **GitHub: none.** Both branches are local,
not pushed, no PR, and **waiting for Phi's go-ahead** (suggested order: `fix/dev-service-worker` first; it's independent
and small).

| Branch | From | Commits |
|---|---|---|
| `fix/dev-service-worker` | `main` `33fbd2b` | `a32ec07` register only in production builds; `0a4e4aa` cache only hashed assets cache-first |
| `feat/discover-polish` | `main` `33fbd2b` | `3a7e72b` P2; `cf04ba0`, `026e914` P3; `fd37855` P4; `8a09268` P5; `c32a010` Help; the docs commit carrying this report |

**Result:** the service worker no longer runs in development and no longer pins un-hashed public files in production.
Every catalog list (Discover, charts, genre, creator, release, home) now renders one shared row: whole-row link,
cover, length, release date, genre, a provenance icon toggletip and a Share / Copy link / Report menu. `/discover` is
wide, with sort, 20 or 50 per page, a result count, filter chips and a mobile filter sheet. The public header shows the
current section and has 44 px links. **Two spec targets were not met and are open decisions** (11 rows above the fold;
the public header at 390 px with 200 % text). Both are below, with numbers, and both are kept visible as `test.fixme`.

## Checklist

- [x] 0.1 Live state: tree clean; `main` = `origin/main` = `33fbd2b`; no open PRs
- [x] 0.2 Baseline: green (unit 1984, integration 434, Vitest 1507, Playwright 188). One Playwright failure,
  `mobile-header.spec.ts:109` (admin, 1024 px, 200 % text, dark), passed 72/72 with `--repeat-each=3`: a load flake,
  not a red baseline
- [x] P1 Service worker (DP1, DP2): `fix/dev-service-worker`
- [x] P2 Row payload and sort (DP3, DP4): `3a7e72b`
- [x] P3 Shared `TrackRow` / `TrackList` (DP5–DP7, DP10–DP12): `cf04ba0`, `026e914`
- [x] P4 `/discover` (DP8, DP11): `fd37855` (11-row target not met, see Open decisions)
- [x] P5 Header nav (DP9): `8a09268` (reflow fallback used, see below)
- [x] P6 Help, tour and docs: `c32a010` and the docs commit
- [x] Close: self-check, this report, prompt copy, Decisions Log, claude-shared code report, handoff, `log.md`

## 2. Audit traceability (the prompt's §2, with status)

| Audit item | Handled in | Status |
|---|---|---|
| §0 / critical 1: stale dev service worker; prod un-hashed `public/` files cached forever; template comments in `sw.js` | P1 | **Done** (`fix/dev-service-worker`) |
| §1 filter row vs list misaligned (866 vs 906) | P4.2 | **Done**: right edges within 1 px at 1280 and 1920 (Playwright) |
| §1 list box looks like a fourth input | P3.1 | **Done**: no outer border; `divide-rule` hairlines |
| §1 cover placeholder 1.25:1 | P3.6 | **Done** (DP12): `border-rule` edge and full-strength icon; numbers below |
| §1 type scale (title = select text) | P3.1 (DP10) | **Done**: 16 px semibold title, 12 px meta |
| §1 header nav 12 px muted | P5 | **Done**: 14 px from 400 px (12 px below, reflow fallback), current section in the foreground |
| §1 filter labels `line-height` 14 px | P4.2 | **Done** on Discover only (`leading-5`); global `Label` left open |
| §1 wordmark | Do not build | Not touched |
| §2 hierarchy, grouping, width, balance, mobile filters | P4.1–P4.6 | **Done** |
| §3 length, release date, genre in the row | P2 + P3 | **Done** |
| §3 sort (Newest, Oldest, A–Z) | P2.3 + P4.3 | **Done**; Most played not built |
| §3 result count | P4.4 | **Done** |
| §3 provenance icon + popover | P3.3 | **Done** |
| §3 row actions: share, copy link, report | P3.4 | **Done**; queue not built |
| §3 play/preview, search, BPM/key/version, price | Do not build | Not built |
| §3 loading state below spec | P3.5 + P4.5 | **Done**: skeleton rows |
| §3 filter options fail silently | P4.6 | **Done**: message, Try again, select disabled |
| §4 / critical 3 / quick win 1: dead row space, 18 px target | P3.2 | **Done**: whole-row link, 44 px buttons |
| §4 "All" looks the same as a filter; chips | P4.4 | **Done**: `data-active` styling and chips |
| §4 copy describes controls (UX8 placeholder) | Do not touch | Not touched |
| §4 "Made with" helper | P4.2 | **Done** |
| §4 "Discover" sets the wrong expectation | Do not build | Not touched |
| §5 targets, current page, focus | P3.2, P5 | **Done** |
| §6 hand-built rows (root fix) | P3 | **Done**: all six surfaces |
| §6 header targets vs 44 px elsewhere | P5 | **Done** |
| §6 / quick win 9: "No artwork" comment | P4.7 | **Done** |
| §7 test data "EF10 check track" | Note only | Not code; Phi can delete it with the D19 creator UI |
| §7 vocals labels jargon | Verified | No change (labels already plain, F16) |
| §8 no skeleton (layout shift) | P3.5 | **Done** |
| Longer-term 1 shared TrackRow with provenance, overflow, play slot | P3 | **Done**; play slot is a comment (ui-reference §13) |
| Longer-term 2 wide dense table, mobile sheet | P4.1, P4.5 | **Done** |
| Longer-term 3 sort + per-page, then search | P2.3, P4.3 | **Done**; search not built |
| Longer-term 4 curated sections / rename | §9 | Not built |
| Longer-term 5 player + previews | §9 | Not built |
| Longer-term 6 type scale in the design system | P3.1 + P6 | **Done**: `frontend.md`, "Track lists" |

## What was built

**P1 (`fix/dev-service-worker`).**
- `frontend/src/app/serviceWorker.ts`: new `setUpServiceWorker`. In production builds it registers `/sw.js` on load.
  In development it unregisters every registration, deletes every `synthcrate-shell-*` cache and, if a worker
  controlled the tab, reloads once (`sessionStorage` guard).
- `main.tsx` calls it.
- `public/sw.js`, cache `synthcrate-shell-v6`:
  - cache-first only for `/assets/`;
  - network-first, with the cache as the offline fallback, for navigations, the manifest and every other same-origin
    GET;
  - `Response.error()` instead of `respondWith(undefined)` on an offline miss;
  - template comments rewritten.
- `frontend.md` gains a "Service worker" section.

**P2.**
- `ChartTrackResponse` gains `DurationMs`, `PublishedAt`, `GenreName`, `GenreSlug` and `VocalsMode` (optional, null
  defaults), filled on every list: the browse list, genre, creator, charts and staff picks (public and admin).
- Genre names come from one query per response (`Application/Catalog/GenreLookup.cs`). The query is skipped when no row
  has a genre; the genre page reuses its loaded genre.
- `GET /api/v1/tracks?sort=newest|oldest|title`, with `Id` as the tie-break. The validator rejects anything else (422).
  The AllowAnonymous row and the Module Map are updated.

**P3.** `features/tracks/components/catalog/`:
- `TrackList`: ul or ol, variant and columns through context, an `aria-hidden` column header.
- `TrackRow`: stretched title link, `relative z-10` secondary controls, sr-only cell prefixes, 56 px.
- `RowProvenance`: 44 px icon toggletip; Escape and outside click close it and return focus.
- `TrackRowActions`: Share, Copy link, Report; an info block where the columns hide.
- `TrackRowSkeleton`.

Shared changes:
- `catalogFormat` (`formatDuration`, `formatReleaseDate` in UTC).
- `DropdownMenuLabel`.
- `ReportDialog` is controllable; its defaults are unchanged and the track page's button and tour anchor are untouched.
- `PublicCatalogTrack` / `ChartTrack` carry the D24 fields.
- `tracksApi` passes `sort`.
- The DP12 placeholder.

All six surfaces adopt the row:
- charts: rank and movement leading; staff picks without movement; skeleton;
- genre: no genre column;
- creator: no creator line;
- release: track number; no cover or creator; length only;
- home: compact rows, skeletons;
- Discover: P4.

**P4.** `/discover`:
- wide layout with its own spacing (16 / 24 / 8 px);
- one row of four selects from `page-md`; the `leading-5` labels, the "Made with" hint, `data-active` and option-error
  states;
- below `page-md`, a "Filters" / "Filters (n)" bottom sheet;
- sort and per page in the URL, reset to page 1, `noindex,follow`, with bad values ignored;
- the result line, chips and "Clear all";
- `LiveAnnouncement`;
- skeleton rows;
- the F7 comment fix.

**P5.**
- Discover is a `NavLink`, and Charts is current on every `/charts/*` page; both carry `aria-current`.
- Every header link is a 44 px target with the focus ring.
- The account button is 44 px around the 32 px circle.
- The header keeps its 57 px height.

**P6.**
- Help, the user manual and the listener tour, in the prompt's wording.
- `frontend.md`: `/discover` is wide; new "Track lists" paragraph.
- ui-reference §1, §3 and §16 status lines.
- Decisions Log DP1–DP12 plus 12 Code decisions.

## DP12: placeholder cover numbers

Contrast ratios against the After Hours canvas / surface, computed from the `index.css` After Hours tokens with
a WCAG relative-luminance script (a one-off, not committed):

| Measure | Light | Dark |
|---|---|---|
| `bg-muted` tile (kept) | 1.11 / 1.23 | 1.25 / 1.15 |
| `bg-accent` tile (rejected) | 1.07 / 1.18 | 1.32 / 1.22 |
| `border-border` edge | 3.99 / 4.43 | 4.46 / 4.13 |
| **`border-rule` edge (chosen)** | **1.95 / 2.16** | **2.04 / 1.89** |
| Icon `muted-foreground/60` on the tile (old) | 2.42 | 3.52 |
| **Icon full `muted-foreground` on the tile (new)** | **5.18** | **7.07** |

The tile tone alone doesn't improve visibility in both themes (`bg-accent` loses in light), so the tone was kept. The
decorative-rule edge and the full-strength icon are clearly more visible in both themes. `border-border` was not chosen:
it's the control-boundary token and would make the tile read as an input, the audit's §1 complaint about the list.

## Header reflow outcome (P5.4)

`mobile-header.spec.ts` covers the signed-in app header, not the public one, and it stayed green. A new Playwright check
measures the public header, signed out.

| Viewport and text size | Links | Overflow |
|---|---|---|
| 320 px, 100 % | all ≥ 44 px | none |
| 360 px, 100 % | all ≥ 44 px | none |
| 1280 px, 100 % | all ≥ 44 px | none |
| 390 px, 200 % | — | 218 px with 14 px text; 169 px on `main` before D24 |

The 390 px row is the worse reflow case the spec's rule anticipates, so the fallback was applied:
`text-xs min-[400px]:text-sm` (12 px below the wordmark's 400 px break). With it the overflow is 171 px, about `main`'s
level. The remaining overflow predates D24: the public header has no fold like the app header's `useHeaderFold`. It is
kept as a `test.fixme` and listed in Known gaps. No link was hidden.

## Tests

| Suite | Baseline | `fix/dev-service-worker` | `feat/discover-polish` |
|---|---|---|---|
| Unit (.NET) | 1984 | not rerun (no backend change) | **1992** (+8) |
| Integration (.NET, Testcontainers) | 434 | not rerun (no backend change) | **440** (+6) |
| Vitest | 1507 | **1528** (+21) | **1545** (+38) |
| Playwright (both projects) | 188 | **190** (+2) | **210 passed, 4 skipped** (+22; the skips are the two `fixme` checks × 2 projects) |

`tsc -b` clean and lint 0 errors (7 existing warnings) on both branches; `dotnet format --verify-no-changes` clean.
Final numbers on `feat/discover-polish` are from the closing run, after the Help commit.

New tests:
- **Backend:** sort validator theory; the row payload on every list; each sort with the Id tie-break; sort combined
  with filters, with a hidden track excluded under every sort; an unknown sort → 422.
- **Vitest:**
  - `serviceWorker.test.ts` (4) and `swRouting.test.ts` (17: the real `sw.js` in a `node:vm` sandbox);
  - `TrackRow.test.tsx` (17);
  - Discover (13 new, 2 updated);
  - header (6);
  - chart and genre page rows;
  - three page tests now find the generator behind the provenance button.
- **Playwright:**
  - no registration on the dev server (it fails when registration is forced: checked);
  - axe with the provenance panel open, then with the actions menu open, on Discover, chart, genre, creator and
    release (both themes);
  - at 360 px: no sideways scroll and both row buttons ≥ 44×44;
  - Discover's Filters button below 800 and one row of selects from 800 (replaces "the filter bar wraps below 800",
    whose subject is gone);
  - right edges within 1 px at 1280 and 1920;
  - row density;
  - public header sizes.

**Not run:** the optional P1 production check (`pnpm build && pnpm preview`, headed, `/sw.js` registers and
`/assets/*` comes from the cache). The sandboxed `swRouting` test covers the routing rules; the production
registration path is the same code as before, now behind `prod: true`.

## Deviations

- **Row height 56 px** (`py-1.5`): the spec's `py-2` around 44 px buttons gives 60 px, against its own "row ≈ 56 px".
- **Tab order follows the visual order** (provenance → title → creator → genre → actions); the spec listed the title
  first.
- **Result count** uses `LiveAnnouncement` + `useResultCountAnnouncement` rather than `<p aria-live="polite">`
  (`frontend.md`: announce only changes the person caused).
- **An unknown `sort` is 422**, the app's validation status, not 400.
- **Genre page has no genre column; release page shows length only**: a column every row would repeat is dropped. A
  missing value renders an empty cell, which keeps the columns aligned under the header.
- **Provenance panel at `z-[60]`**, under the sticky header (`z-[100]`), instead of above it.
- **Header link text is 12 px below 400 px** (DP9 says 14 px; the spec's own reflow fallback).
- **Discover's result line is 44 px tall only when chips show**, and the header keeps its height (`py-1.5`).
- **`swRouting.test.ts` runs in jsdom**: the shared Vitest setup needs `window`.
- **P1 as two commits**, as named; **P3 as two commits**, as named.

## Open decisions (for Desktop / Phi)

1. **"At least 11 rows above the fold at 1280×900" (P3 Playwright, DP5 target "11–12 rows").** Measured: the list
   starts at y = 338, so 9 rows fit whole and 10 in part. The chrome above it:
   - the 57 px site header and the layout's 40 px top padding;
   - the title and lede;
   - the labelled selects and the "Made with" hint;
   - the count line and the column header.

   11 whole rows need the list at y ≤ 274, 64 px higher. Options:
   - drop or inline the hint;
   - move the count onto the column-header line;
   - tighten Discover's top padding;
   - drop the column header;
   - or set the target at 9.

   The current density is guarded (56 px rows, ≥ 9 rows); the 11-row check is `test.fixme`.
2. **The public header at 390 px with 200 % text overflows** (171 px; 169 px before D24). It needs a fold like the app
   header's `useHeaderFold`, or a menu for Sign in / Sign up below a threshold. A design decision, out of D24's scope.
3. Carried from the prompt: whether `leading-5` becomes the global `Label` default (only Discover's labels changed),
   and whether `@radix-ui/react-popover` is added later (not added).

## Help surfaces

- `helpContent.ts`:
  - `discover-browse`: summary, five steps, keywords;
  - `listener-charts` step 3;
  - `listener-ai-labels`: new first step;
  - `listener-report-content`: new tip.
- `public/user-manual/index.html`: the same four.
- `tours/listenerTour.ts` step 1.
- P1 has no user surface (`[skip-help-sync]`). P5 needs no Help change: link names and places are unchanged.

## Known gaps

- The two open decisions above (both visible as `test.fixme`).
- One extra genre query per list response (DP3, by design).
- Text on a row's title can't be selected under the stretched link (accepted by the spec).
- The P1 production preview check wasn't run (above).
- The baseline's `mobile-header.spec.ts:109` load flake (passed on rerun; not seen in this run's full suites).
- `SeoQueries.cs` changed only in the catalog read handlers it hosts (genre and creator lists, the browse list). The SEO
  payloads, JSON-LD, crawler shell and sitemap are untouched.

## Self-check (§7)

- Nothing in §4 is touched:
  - `git diff main --stat` shows no nginx, CSP, `index.html`, `package.json`, lockfile, `.csproj` or CD change;
  - the Discover lede, `ROUTE_META`, `Wordmark`/`BrandMark`, the Charts `sm` rule, chart ranking and the track page's
    provenance panels are unchanged.
- No new packages. No `console.log`, PII or secrets added (gitleaks ran on every commit).
- Help is updated on `feat/discover-polish`; P1 carries `[skip-help-sync]`.
- Every row of the §2 table above has a status.

## Local verify commands

```bash
# P1
git checkout fix/dev-service-worker
cd frontend && corepack pnpm install --frozen-lockfile
node node_modules/typescript/bin/tsc -b && corepack pnpm lint
node node_modules/vitest/vitest.mjs run src/app
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/public-page-breakpoints.spec.ts -g "service worker"

# P2–P6
git checkout feat/discover-polish
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm install --frozen-lockfile
node node_modules/typescript/bin/tsc -b && corepack pnpm lint && node node_modules/vitest/vitest.mjs run
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test
```

By eye (the run-synthcrate-app skill; MySQL on 13306): open `/discover` at 1280 px and at 360 px, open a row's AI icon
and its "…" menu, then sort by Title A–Z and choose 50 per page.
