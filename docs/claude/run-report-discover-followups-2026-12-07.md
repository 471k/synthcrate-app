# Run report: Discover follow-ups (D49, 2026-12-07)

Prompt: `docs/claude/overnight-prompt-discover-followups-2026-12-07.md` (Desktop's D49), run as Part A of the combined
overnight prompt (`docs/claude/overnight-prompt-d49-d50-2026-12-07.md`, in D50's records commit). Run by Claude Code,
autonomously, on 2026-12-07 from 03:16 (Europe/Paris). Decisions: PD96–PD98, PD100 (Phi) and DB1–DB3 (Desktop).
GitHub go-ahead: PD102, this branch only.

This report is in the branch's records commit, so it is written before the PR exists. The PR number, the 7 checks, the
merge commit and the post-merge runs are in `claude-shared\handoffs\code-report-discover-followups-2026-12-07.md`.

**No phase hit a STOP, and nothing differs from the spec.** No Code decision (D49-Cn) was needed.

## 0. Live state and baseline

Live state matched §0.1: `main` = `origin/main` = `537ca9b` ("Merge pull request #68 …"), a clean tree, open PRs #56
and #63 (Dependabot) only. Branch `feat/discover-followups-2026-12-07` from `537ca9b`.

One thing outside the prompt: the first `git fetch --prune` failed on a third stale lock from Desktop's 02:39 fetch,
`.git/refs/remotes/origin/feat/discover-audit-fixes-2026-12-06.lock` (0 bytes, no git process running). It was moved
to `.git/stale-ref-lock-desktop-2026-12-07`, beside Desktop's two, and the fetch then pruned the merged D48 branch's
remote ref. All three files are empty and safe to delete.

Baseline on `537ca9b`, suites one after another, green on the first run:

| Suite | Expected | Measured |
|---|---|---|
| Build (Release, `--no-incremental`) | 0 errors | 0 errors |
| Unit | 2067 | 2067 passed |
| Integration | 497 | 497 passed |
| `dotnet format --verify-no-changes` | clean | clean |
| `tsc -b` | clean | clean |
| Lint | 0 errors / 7 warnings | 0 errors / 7 warnings |
| Vitest | 1732 | 1732 passed (164 files) |
| Playwright (both projects) | 278 | 278 passed (13.3 min) |
| `test:csp` | 14 | 14 passed |
| Entry chunk | 296.4 KB of 325 KB | 296.4 KB gzip |

## 1. P1. Sort always in the header (PD97, DB1, DB2). Commit `974a16c`

- `DiscoverPage.tsx`: `sortInHeader = hasTracks` (filtered or not). A second flag, `countInHeader = !filtered &&
  hasTracks`, keeps the D26/D48 rule for the count. `sortLeavesGrid` is gone: from `page-lg` the filter grid is always
  `page-lg:grid-cols-4` and its Sort cell always `page-lg:hidden`. D37's five-column template is no longer in the code.
- **Filtered header (DB1):** `headerStart` is an `aria-hidden` "Title" (it inherits the header row's
  `text-xs font-medium text-muted-foreground`, as `TrackList`'s own label does), then
  `SortSelect id="discover-sort" … inline`, in the same `flex items-center justify-between gap-3` cell. The count stays
  on the result line with the chips.
- **No tracks (DB2):** an empty catalog, a filter that matches nothing and a failed request have no Sort control from
  `page-lg`; while a list first loads, filtered or not, the grid is already four columns there.
- The 800–1099 grid (`discover-grid-sort`, second line) and the phone sheet (`discover-sheet-sort`) are unchanged.
- The result line is hidden from `page-lg` only when unfiltered with tracks; the list wrapper's `page-lg:mt-3` applies
  whenever Sort is in the header.

### Measurements

Chromium, 20 mocked tracks. "Box" is between CSS boxes. 1100×900 gave the same numbers as 1280×900.

| View | List top (y) at 1280×900 | Rows above the fold at 1280×900 | At 1920×1115 | Header row | Filter row (hints included) → column labels (box) |
|---|---|---|---|---|---|
| Unfiltered, before and after | 306 | 10 | 14 rows | 53 px | 26 px |
| Filtered, before (D48 report) | 342 | 9 | not measured | 25 px | not measured |
| Filtered, after (one chip or two) | 374 | 9 | 13 rows | 53 px | 94 px |

- Filtered: +28 px for the header row (25 → 53) and +4 px for `page-lg:mt-3` (342 → 374). 374 + 9 × 57 = 887, so 9
  rows fit whole, as before; a tenth needs the list to start at 330 or higher. **Step 4's guard is added:** "with a
  filter set at least 9 of 20 rows sit above the fold", pitch 57, list top at most 374, beside the unfiltered guard
  (unchanged: at least 10, list top at most 306).
- The gap is at least 24 px (box) in both views (26 and 94); `e2e/discover-ai-use.spec.ts` checks both at 1280 and 1920.
- Sort's left edge and width are the same with and without a filter at 1280 (checked in the same spec).

### Tests

- Vitest `DiscoverPage.test.tsx` (37, 36 before): the three tests of the old rule are rewritten (filtered with tracks →
  Sort in the header beside "Title", grid four columns, `?sort=` updated with the filter kept and the page reset; empty,
  filtered-and-empty and error → no `discover-sort`, grid four columns; loading, filtered or not, → four columns), and
  one is new (the three ids stay unique with a filter set).
- Playwright `e2e/discover-ai-use.spec.ts` (10 tests × 2 projects, 8 before): the filtered test now runs at 1100 and
  1280 and expects `discover-sort` in the header and four controls in the filter row; new: Sort at the same place with
  and without a filter, and choosing one in the filtered header; new: filtered at 1000 keeps the grid's Sort; the DA4
  gap test covers both views; the axe test with a filter set checks Sort is in the header.
  `e2e/public-page-breakpoints.spec.ts` (+1 × 2 projects): the filtered density guard; the 1280 header/chips test also
  expects Sort in the filtered header and four controls in the row.
- Docs: `frontend.md` (Discover's filters and Sort; `TrackList headerStart`), ui-reference §11 status line.

## 2. P2. Rename the classification article (PD98, DB3). Commit `5d8e6c6`

- `helpContent.ts` `listener-ai-labels`: `title` is "What “Fully AI” and “AI-assisted” mean" (typographic quotes,
  literal). The id and every `relatedArticleIds` entry are unchanged. **Keywords: no edit needed**, they already held
  "fully ai", "ai-assisted" and "ai label".
- Manual `index.html`: the menu link, the section `h2` and the five "Related" links, 7 occurrences, the anchor
  unchanged. The file is UTF-8 (`<meta charset="UTF-8" />`), so the quotes are literal there too.
- **Step 3, remaining "AI label" strings** in `frontend/src`, the manual, the tours and `e2e` (none changed; none
  names this article or the track's label to a user):
  - keywords "ai label" in `helpContent.ts` for `discover-browse` and `listener-ai-labels` (search terms, kept on
    purpose);
  - comments: `helpContent.ts` (the new note on the title), `DiscoverPage.tsx:130`, `e2e/discover-ai-use.spec.ts:5`;
  - test names: `DiscoverPage.test.tsx` (the D37 `describe`), `TrackRow.test.tsx:290`, and the new tests' own text.
  - Tours: `listenerTour.ts` doesn't mention the title or "AI label" (checked; its first step says "AI use").
- Tests: `helpContent.test.ts` (+3): the title and no article titled "AI label"; Help search finds the article by
  "Fully AI" and "AI-assisted" (title) and by "AI label" (keyword); the manual has the new title in the menu, the
  heading and all six links on the same anchor, and the old title nowhere. No existing test asserted the old title.

## 3. P3. Row tag on release pages (PD100). Commit `f35e8b0`

- Contracts: `PublicReleaseTrackResponse(Guid Id, string Title, string Slug, int? DurationMs, string? GeneratorName,
  string? AiClassification = null)`: appended with a default, as the prompt proposes.
- `GetPublicReleaseHandler`: `AiClassification: t.Provenance?.AiClassification?.ToString()`, the mapping of
  `ChartTracks.Map`. No new query, no new `Include`; `WherePubliclyVisible()` and the validator are unchanged, and the
  endpoint keeps its `AllowAnonymous` row.
- Frontend: `PublicRelease.tracks[]` gains `aiClassification: AiClassification | null`. `PublicReleasePage` already
  passes each track to `TrackRow`, so the tag and the toggletip's first line follow from the type; only comments
  changed in `PublicCatalogPages.tsx` and `TrackRow.tsx`.
- **Step 4, the row for D48's table** (text column in px at 360 / 390 / 414 / 800 / 1100 / 1280):

  | Surface | Text column | Tag |
  |---|---|---|
  | Release page | 172 / 202 / 226 / 580 / 520 / 520 | shown at every width |

  A release row has no cover and no creator line; from `page-lg` the length column and its gap take 60 px (580 → 520).
- Tests: integration `SeoEndpointTests.TheReleasePage_CarriesEachTracksAiClassification_AndStillLeavesOutHiddenAndTakenDownTracks`
  (five tracks on one release: "FullyAi", "AiAssisted", null for a track without provenance; a hidden and a taken-down
  track are absent; the wire name `aiClassification`); Vitest `SeoPages.test.tsx` (+1: a tag for each classified track,
  none for null, the link names unchanged); Playwright `e2e/track-row-tag.spec.ts` (+2 × 2 projects: the tag at the six
  widths with the row pitch at 57 px, and axe on the release page at 1280 and 360).
- Docs: `frontend.md` "Track lists" (release rows carry the label; the measured column). `backend.md` doesn't list the
  public release payload: no change.

## 4. Tests

Final self-check at `f35e8b0` (the last code commit; the records commit after it adds files under `docs/claude/`
only), suites one after another:

| Suite | Result |
|---|---|
| Build (Release, `--no-incremental`) | 0 errors, 0 warnings |
| Unit | 2067 passed |
| Integration | 498 passed (497 before, +1) |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors / 7 warnings |
| Vitest | 1737 passed (164 files; 1732 before, +5) |
| Playwright (both projects) | 288 passed, 12.6 min (278 before, +10: 5 tests × 2 projects) |
| `test:csp` | 14 passed |
| Entry chunk | 296.4 KB gzip of 325 KB (unchanged) |

No test failed at any point in the run, so PD65 was never used: the baseline and the final self-check were each green
on their first run.

No log statement was added or changed, so no PII in logs. No package was added. §3 was not touched: the row tag's
threshold and the toggletip, the filter hints, row height and pitch, the 44 px targets, the unfiltered density guard,
the home page and its rails, the account pages and menu, filter values and URL parameters, the detector's wording,
nginx, the CSP.

## 5. Help surfaces

| Phase | `helpContent.ts` | Manual (`public/user-manual/index.html`) | Tour |
|---|---|---|---|
| P1 | **No Help change.** Checked `discover-browse`'s step: "Use Genre, Made with, Vocals and AI use to narrow the list. Change the order with Sort, above the list on a computer, or in "Filters" on a phone." True with and without a filter | the same sentence in `#discover-browse`, unchanged | none |
| P2 | `listener-ai-labels`: title (keywords already complete) | the title in the menu, the `h2` and five "Related" links | none mention it |
| P3 | **No Help change.** Checked `listener-ai-labels`'s first step: "Lists show the label next to each track's title where the row has room: "Fully AI" or "AI-assisted". Chart rows and other narrow rows show the title only." It names no pages, and holds for release pages | the same step in `#listener-ai-labels`, unchanged | none |
| P4 | no Help change (records) | | |

## 6. Decisions recorded (architecture.md Decisions Log)

PD96–PD103 (Phi, status page, 2026-12-07 02:47 and 02:58; PD99, PD101 and PD103 "carried out by a later spec"),
DB1–DB3 (Desktop spec, D49). D48-C2 is marked "confirmed by Phi (PD96)" and DA3 "extended by PD97". No Code decision.

## 7. Open items for Desktop

1. **Nothing waits on a decision from this run.**
2. The filtered Discover view starts 32 px lower than before (374 instead of 342 at 1280×900) and still shows 9 rows;
   the prompt's arithmetic said 28, the extra 4 px is the `page-lg:mt-3` the prompt asked for.
3. With no tracks there is no Sort control from 1100 px (DB2), also while a list first loads.
4. The listener menu's "Account" target is unchanged (PD103: Desktop's auth spec first).

## 8. Known gaps

- Playwright runs on the Vite dev server in Chromium only (as in D48).
- The release-page widths were measured with long titles and a release without a cover; the cover sits in the page
  header, not in the rows, so it doesn't change the rows' text column.

## 9. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend
pnpm exec tsc -b && pnpm lint && pnpm test
pnpm build && node scripts/check-bundle-size.mjs
PLAYWRIGHT_PORT=5098 pnpm exec playwright test e2e/discover-ai-use.spec.ts e2e/public-page-breakpoints.spec.ts \
  e2e/track-row-tag.spec.ts
PLAYWRIGHT_PORT=5098 pnpm exec playwright test      # both projects, about 15 minutes
pnpm test:csp                                       # Docker running
```

By eye, signed out, at 1280 px or wider:
- `/discover`: Sort is in the list's header row, right-aligned beside the count. Set any filter: Sort stays where it
  was, the header's first cell now says "Title", and the filter row is still four controls.
- Help (footer) → "What “Fully AI” and “AI-assisted” mean" in the menu; `#listener-ai-labels` still opens it.
- A release page: each track shows "Fully AI" or "AI-assisted" after its title.
