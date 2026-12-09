# Run report: Discover extras (D53 Part B, 2026-12-09)

Prompt: `docs/claude/overnight-prompt-remaining-audit-work-2026-12-09.md` (Desktop's D53), Part B. Run by Claude Code,
autonomously, on 2026-12-09 from about 14:45 (Europe/Paris). Decisions: DX1–DX4 (Desktop spec), D53-C7 and D53-C8
(Code). GitHub: PD119.

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-09.md`.

**No STOP.** B1–B4 are built as written. No migration, no new package, no CSP change, no new endpoint (one new query
parameter on an existing anonymous endpoint; its AllowAnonymous Exceptions row is updated).

## 0. Baseline

Branch `feat/discover-extras-2026-12-09`, started from `ce793a8` while Part A's checks ran and rebased onto `5af7746`
(Part A's merge commit) before anything was pushed. Baseline: Part A's numbers, 2376 / 644 / 1871 / 318 / 15, lint
0 / 7, entry 299.0 KB of 325 KB.

## 1. What was built

| # | Change | Commit |
|---|---|---|
| B1 backend | `GetPublicTrackListQuery.Released`: `7d`, `30d` or `365d` keeps `PublishedAt >= now - period` (the handler takes `TimeProvider`); `GetPublicTrackListValidator.ReleasedWindows`; anything else is 422; endpoint parameter `released` | `c9320c0` |
| B1 frontend | Discover's fifth filter "Released" (Any time, Past week, Past month, Past year): `?released=`, chip "Released: Past week", Clear all, noindex, the result-count announcement key; `FilterSelect` gained `allLabel` ("Any time"). From page-lg the filter row is `grid-cols-5` (Sort stays in the list header); page-md to page-lg three columns of six controls (Genre, Made with, Vocals / AI use, Released, Sort); below page-md the Filters sheet holds all six. Help in the same commit | `9664d3c` |
| B2 | `coverPlaceholder.ts` (FNV-1a over the key, eight classes written out whole); `CoverArt` gains `placeholderKey`; the placeholder is `bg-muted bg-linear-to-br from-cover-N-from to-cover-N-to` with the `Disc3` icon at `opacity-40` and `aria-hidden`; tokens `--color-cover-1..8-from/to` in `@theme`, dark values in both dark blocks of `index.css` | `9b10ba9` |
| B3 | The wordmark `text-sm` to `text-sm page-md:text-base` | `38d7341` |
| B4 | frontend.md "Accent"; `scripts/check-raw-palette.mjs` and `scripts/raw-palette-allowlist.json`; `pnpm lint` runs it, `pnpm lint:palette` alone | `199ce8c` |

Not built, as the prompt says: a length filter.

### Measurements (Playwright, light theme, mocked API, 2026-12-09)

| What | Before | After |
|---|---|---|
| Discover at 1280x900, unfiltered: rows above the fold | 10 (guard: at least 10) | 10, list top 306 px |
| Discover at 1280x900, filtered (genre or Released): rows above the fold | 9 (guard: at least 9) | 9, list top 374 px |
| Header at 800 and 1280: height, wordmark size | 57 px, 14 px | 57 px, 16 px, no overflow |
| Header at 390 (monogram, unchanged by B3) | 57 px, not folded | 57 px, not folded, no overflow |
| Header at 390 with 200 % text | folded | folded (113 px: the 44 px targets scale with the text), no overflow |

The fifth filter fits the page-lg row without changing its height, so the density guards hold.

### Raw palette counts (B4)

At the start: 223 raw palette class uses in 32 files under `src/features` and `src/layouts`, 198 distinct file and
class pairs. All 198 pairs are allowlisted; none migrated in this run (D53-C8). Guard result on the branch:
"raw-palette ok: no new raw palette classes (198 allowlisted)".

## 2. Tests

| Item | Tests |
|---|---|
| B1 | Unit `SeoTests.PublicTrackList_Released_TakesTheThreePeriodsOnly` (null, empty, 7d, 30d, 365d pass; 7D, 1d, week, -7d fail). Integration `PublicTrackBrowseEndpointTests`: a fixed clock (`FixedClock`), tracks published just inside and just outside each window, and the boundaries; a bad value is 422. Vitest `DiscoverPage.test.tsx`: the options, URL, API parameter, Any time clears, chip, Clear all, noindex, an unknown value ignored; the existing grid and id tests updated to five columns and six controls. Playwright `discover-ai-use.spec.ts`: five filters in one row at 1100, 1280 and 1920, six in the sheet at 360, two lines at 1000, and a new Released test at 800, 1100 and 1280 (URL, request, chip, no sideways scroll, axe); `public-page-breakpoints.spec.ts`: the second row at 800 is AI use, Released, Sort; the density guards unchanged and green |
| B2 | Vitest `coverPlaceholder.test.ts`: the same key always gets the same pair, known hash values, 400 keys cover all eight pairs with none over twice its share, no key gets the first pair, classes name tokens only. The existing cover and row tests unchanged and green; `release-cover-editor`, `track-row-tag` and `artist-profile-page` e2e green in both themes; the built CSS holds the tokens (light once, dark in each dark block) and the gradient classes |
| B3 | `public-header-footer`, `mobile-header` and `public-page-breakpoints` e2e green in both themes (57 px header, 44 px targets, fold) |
| B4 | Vitest `scripts/__tests__/checkRawPalette.test.ts`: finds raw classes (with opacity, not tokens or longer names), fails on a new one and passes it once listed, ignores tests and `src/shared`, reports a stale entry, and passes on the real source with the real allowlist with no stale entries |

## 3. Help surfaces

- B1: `helpContent.ts` `discover-browse` (keywords, summary, step 2), the manual's `#discover-browse` (lede and step), the
  listener tour's Discover step ("… AI use or release date …").
- B2, B3, B4: no Help change (no user action changes).

## 4. Suite on the branch

| Suite | Before (Part A) | After |
|---|---|---|
| Unit | 2376 | 2385 (+9) |
| Integration | 644 | 649 (+5) |
| Vitest | 1871 | 1885 (+14, 173 files) |
| Playwright | 318 | 320 (+2), green on the first run |
| `test:csp` | 15 | 15 |
| Lint | 0 / 7 | 0 / 7, raw-palette ok |
| Entry chunk | 299.0 KB | 299.1 KB of 325 KB |

## 5. Open items

- Questions for Phi: none from this part.
- Migrating the 198 allowlisted raw palette uses to tokens needs its own run with contrast measurements.

## 6. Known gaps

- D53-C7: a track row seeds its placeholder with the track id (the row carries no release), so a release's page and its
  tracks' rows can show different gradients. Adding the release slug to `PublicCatalogTrack` would fix it.
- The "Released" windows count back from now in UTC, not from local midnight.
- The guard reads class names as text; a raw class built from string pieces at run time would not be seen.

## 7. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend
node node_modules/typescript/bin/tsc -b
node node_modules/eslint/bin/eslint.js . && node scripts/check-raw-palette.mjs
node node_modules/vitest/vitest.mjs run
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/discover-ai-use.spec.ts e2e/public-page-breakpoints.spec.ts
```
