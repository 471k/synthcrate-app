# Run report: Discover audit fixes (D48, 2026-12-06)

Prompt: `docs/claude/overnight-prompt-discover-audit-fixes-2026-12-06.md` (Desktop's D48). Run by Claude Code,
autonomously, from 2026-12-06 evening to 2026-12-07 (Europe/Paris). Decisions: PD88–PD92, PD94, PD95 (Phi) and
DA1–DA7 (Desktop). GitHub go-ahead: PD95, this branch only.

This report is in the branch's records commit, so it is written before the PR exists. The PR number, the 7 checks, the
merge commit and the post-merge runs are in `claude-shared\handoffs\code-report-discover-audit-fixes-2026-12-06.md`.

**No phase hit a STOP.** Two things differ from the spec and are open for Desktop (§7): the row tag gives way on
narrow rows (D48-C2), and Discover shows 10 rows above the fold at 1280×900, not 11 (the prompt's step 4 allows it).

## 0. Live state and baseline

Live state matched §0.1: `main` = `origin/main` = `1359890` ("Merge pull request #67 …"), a clean tree, open PRs #56
and #63 (Dependabot) only. Branch `feat/discover-audit-fixes-2026-12-06` from `1359890`.

Baseline on `1359890`:

| Suite | Expected | Measured |
|---|---|---|
| Build (Release) | 0 errors | 0 errors |
| Unit | 2067 | 2067 passed |
| Integration | 497 | 497 passed |
| `dotnet format --verify-no-changes` | clean | clean |
| `tsc -b` | clean | clean |
| Lint | 0 errors / 7 warnings | 0 errors / 7 warnings |
| Vitest | 1707 | 1707 passed (164 files) |
| Playwright (both projects) | 246 | 245 passed, 1 failed; full rerun 246 passed |
| `test:csp` | 14 | 14 passed |
| Entry chunk | 296.3 KB of 325 KB | 296.3 KB gzip |

The one Playwright failure was `[chromium-dark] e2e/scroll-restoration.spec.ts:26` (`scrollY` 237, expected 500, in a
5 s poll); it passed in `chromium-light`, and nothing in the frontend had been edited. PD65: the whole suite was run
again once, in a separate worktree of `1359890`, and was entirely green (246 passed, 17.9 min). Baseline green.

## 1. P1. Track rows (PD90, DA1, DA2). Commit `512c257`

- **Empty cells (DA1).** `TrackRow`'s `Cell` renders `NotSet` for a Genre, Released or Length cell with no value: `—`
  (`aria-hidden`) plus `sr-only` "Genre: not set" (or "Released", "Length").
- **Row tag (DA2).** After the title link, on the title's line: a `<span data-testid="row-ai-tag">` with the text from
  `CLASSIFICATION_LABELS`, only when `aiClassification` is known. Title and tag share a
  `flex min-w-0 items-center gap-2` line; the title keeps `truncate`, the tag is `shrink-0`. The tag is 18 px tall on a
  24 px line: the row stays 56 px, the pitch 57 px. It is plain text under the stretched link, so a click on it opens
  the track, and it is not part of the link's name.
- **Deviation, D48-C2 (Code decision, open for Desktop).** Built to DA2's letter ("the tag stays visible", "on every
  surface"), the tag took the whole text column on a chart row at 360 px: the title had no width and Playwright
  reported the row's link as hidden. The row's text column is now a size container and the tag shows only when that
  column is at least 9.5rem (152 px: the widest tag 81 px, its 8 px gap, 63 px of title).

  | Surface | Text column (px) at 360 / 390 / 414 / 800 / 1100 / 1280 | Tag |
  |---|---|---|
  | Discover | 156 / 186 / 210 / 596 / 556 / 608 | shown at every width |
  | Genre page | 156 / 186 / 210 / 564 / 380 / 380 | shown at every width |
  | Creator page | 156 / 186 / 210 / 564 / 224 / 224 | shown at every width |
  | Chart page | 60 / 90 / 114 / 468 / 128 / 128 | shown at 800 only |
  | Home rails | 120 / 150 / 174 / 560 / 121 / 139 | shown at 414 and 800 only |

  Where the tag is hidden the label is still the first line of the provenance toggletip. At 320 px Discover's column
  is 116 px, so no tag there either. The home page's own code was not touched (§3); its rails use the shared row, and
  with this threshold they look as before at 360, 390, 1100 and 1280.
- **Release pages show no tag:** `PublicReleaseTrackResponse` has no `AiClassification`. Adding it is a contract
  change, not made here.
- Tests: Vitest `TrackRow.test.tsx` (26, of which 6 new); Playwright `e2e/track-row-tag.spec.ts` (8 tests × 2
  projects: tag position and pitch at 1280, dashes, Discover at 360, a chart at 360 and 1280, a click on the tag,
  axe on Discover, a chart and a genre page at 1280 and 360).
- Docs: `frontend.md` "Track lists" (three bullets), ui-reference §3 and §15.

## 2. P2. Discover page (PD88, PD89, PD91, DA3, DA4). Commit `2f7ba44`

- **Sort (DA3).** One `SortSelect` component, three ids: `discover-sort` in the list's header row (from `page-lg`,
  unfiltered, with tracks), `discover-grid-sort` in the filter grid (from `page-md` to `page-lg`; and from `page-lg`
  when a filter is set, the catalog is empty or the request failed), `discover-sheet-sort` in the Filters sheet. The
  page-lg filter grid is `grid-cols-4` when Sort has left it.
- **D48-C1 (Code decision).** While an unfiltered list first loads, the grid is already four columns with its Sort
  hidden from `page-lg`. Built as DA3 lists it ("loading" keeps Sort in the grid), the row reflowed from five columns
  to four when the tracks arrived.
- **Subtitle and meta (PD89):** both read "Browse every track on SynthCrate. Filter by genre, AI tool, vocals or AI
  use." The UX8 comment is kept.
- **Rename (PD91):** the filter is "AI use" in the select's label, the chip, the API's 422 message
  (`SeoQueries.cs`: "Unknown AI use filter."), `tracks.types.ts`'s comment, `DiscoverPage.test.tsx`,
  `e2e/public-page-breakpoints.spec.ts`, and `e2e/discover-ai-use.spec.ts` (renamed with `git mv`, then rewritten).
  Values, the URL parameter and the hints are unchanged.
- **Count cell:** keeps `text-foreground`. It is data, and the column labels beside it are muted labels; axe passes.

### Spacing and density, measured at each step

Chromium, 20 mocked tracks, unfiltered. "Box" is between CSS boxes; "ink" is between the glyphs, the way Desktop's
audit measured its screenshot. 1280×900 and 1920×1115 gave the same vertical numbers.

| Step | List top (y) | Rows above the fold at 1280×900 | Header row | Filter row (hints included) → column labels: box / ink | Lede → filter labels: box / ink |
|---|---|---|---|---|---|
| Before (`512c257`) | 270 | 11 | 25 px | 8 / 14 | 12 / 20 |
| Step 1: Sort in the header | 298 | 10 | 53 px | 22 / 28 | 12 / 20 |
| Steps 2–3: `page-lg:mt-3` on the list wrapper, `page-lg:mt-4` on the filter grid | 306 | 10 | 53 px | 26 / 32 | 16 / 24 |

- **DA4:** 22 px (box) after step 1 was under 24, so the list wrapper got `page-lg:mt-3`, only while Sort is in the
  header: 26 px box, 32 px ink.
- **Gaps (F5).** The audit's 21, 15 and 9 px are ink gaps; the CSS box gaps were already on the 4 px grid. 21 → 24:
  `page-lg:mt-4` on the filter grid. 15 → 32: DA4. 9 (rule to first row): inside the shared row and its 56 px height,
  not touched (§3).
- **Density (step 4): 10 rows, list top y = 306.** An eleventh row needs the list to start at 273 or higher; with a
  44 px control in the header row the list can't start above 298. The guard in
  `e2e/public-page-breakpoints.spec.ts` is now "at least 10", with the list top at most 306 and the numbers in its
  comment. At 1920×1115: 14 rows, as before. A filtered view at 1280×900 shows 9 rows, as before (list top 342, 338
  before).
- Tests: Vitest `DiscoverPage.test.tsx` (+6: Sort in the header and not in the grid, filtered keeps the grid, empty
  and error keep the grid, the loading layout, one control per id, the meta description); integration: the 422's
  message; Playwright `e2e/discover-ai-use.spec.ts` (8 tests × 2 projects: four filters and Sort in the header at
  1100, 1280 and 1920; DA4 at 1280 and 1920; choosing a sort; filtered at 1280; the wrap at 1000; the sheet's five at
  360; axe with a filter and without).
- Docs: `frontend.md` (Discover's filters and Sort), ui-reference §11.

## 3. P3. Public header and footer (PD92, DA5, DA6, DA7, F12). Commit `2ed3435`

- **Contained row (PD92):** `mx-auto w-full max-w-6xl px-4 py-1.5`. Wordmark and Discover's `h1` left edges: 80 / 80 px
  at 1280, 400 / 400 px at 1920 (16 / 80 and 16 / 400 before). The header is still 57 px; the fold tests pass
  unchanged.
- **Active nav (DA7):** a 2 px `bg-primary` line inside the current link. Primary on the canvas: 5.49:1 light,
  3.48:1 dark (a non-text indicator needs 3:1). The folded "Site menu" item keeps weight and colour only.
- **Initials circle:** `bg-primary/15 border-primary/40 text-link`, hover `bg-primary/25`.

  | Theme | Initials at rest | Initials on hover | Before (raw violet) |
  |---|---|---|---|
  | Light | 5.77:1 | 4.86:1 | 5.95:1 |
  | Dark | 8.67:1 | 7.79:1 | 8.25:1 |

  `text-primary` was not used for the initials: 4.30:1 in light, 3.07:1 in dark.
- **Account menu (DA5, DA6):** "Help" for every role, a plain link to `/user-manual/index.html`. A listener gets
  "Account" → `/account/change-password`, the first account page a listener can open (the signed-in layout's sidebar
  lists Change email and Delete account); creator, label manager and admin keep "Dashboard".
- **Footer (DA5):** "Help" first; the nav's label is "Help and policy links".
- **Select chevron (F12):** `text-muted-foreground` instead of `opacity-50`, in the shared `ui/select.tsx`. The whole
  Vitest suite and the axe specs pass with it.
- **Benchmark.** Bandcamp's footer has "Help" (to `get.bandcamp.help`), fetched 2026-12-06. beatport.com,
  support.beatport.com and help.soundcloud.com answered 403 to automated fetches, and soundcloud.com served an
  unsupported-browser page, so their footers and account menus are **not verified**; search results only confirm that
  their help centres exist. The change doesn't depend on them (F11).
- Tests: Vitest `PublicPageHeader.test.tsx` (+12) and `SiteFooter.test.tsx` (+1); Playwright
  `e2e/public-header-footer.spec.ts` (4 tests × 2 projects: edges at 1280 and 1920, the indicator, the footer link
  opens the manual, a signed-in listener's menu with axe at 1280 and 360).
- Docs: `frontend.md` (public header and footer since D48).

## 4. P4. The published track with no duration and no genre (F13). Report only

No code or data was changed.

- **Duration: no track can have one today.** `Track.DurationMs` has a private setter and no domain method writes it.
  The only `IAudioInspector` is `NotConfiguredAudioInspector`, which returns `AudioInspectionResult.Unavailable`
  (decision F12 is open; `docs/specs/audio-inspection-and-worker.md` says "ports only").
  `CompleteOriginalUploadHandler` (`SynthCrate.Application/Uploads/UploadCommands.cs`) passes only
  `inspectionPending: !inspection.Available` to `Track.AttachOriginal`, which takes no duration.
- **Genre: no creator can set one today.** `Track.GenreId` is nullable and `Track.Publish` has no genre rule. There is
  no genre seed and no endpoint that creates a genre (`GET /api/v1/genres` and `GET /api/v1/genres/{slug}` only;
  genres exist only in integration tests). The creator's track form has no genre field.
- **Local database (read-only, counts only):** 1 published, non-deleted track; it has no duration, no genre,
  `InspectionPending` set and an original attached. 2 track rows in all (1 soft-deleted); 0 rows with a duration;
  the `genres` table has 0 rows.
- **Proposed fix (Desktop decides):**
  1. Duration arrives with the F12 inspector: a domain method that stores the measured duration, called from the
     upload completion (or the worker), and a backfill job over tracks with `InspectionPending`.
  2. Genre needs a taxonomy decision first (a seeded list, or admin-managed genres), then a genre select in the
     creator's track form, then optionally a publish rule ("a track needs a genre to be published") and a backfill.
  3. Until then DA1's dash is the honest display: every row shows `—` for Length, and for Genre until one is set.

## 5. Tests

Final self-check at `2ed3435` (the last code commit; the records commit after it adds files under `docs/claude/`
only):

| Suite | Result |
|---|---|
| Build (Release, `--no-incremental`) | 0 errors, 0 warnings |
| Unit | 2067 passed |
| Integration | 497 passed |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors / 7 warnings |
| Vitest | 1732 passed (164 files; 1707 before, +25) |
| Playwright (both projects) | 278 passed, 15.3 min (246 before, +32: 16 tests × 2 projects) |
| `test:csp` | 14 passed |
| Entry chunk | 296.4 KB gzip of 325 KB (296.3 before) |

Reruns under PD65 during the run, both entirely green on the rerun:
- Baseline Playwright, `scroll-restoration.spec.ts:26` in `chromium-dark` (§0).
- P2 integration, `NotificationPreviewLinkTests.NoLogLine_CarriesTheLinkToken_WithProductionLogLevels` (496 of 497),
  while Vitest ran on the same machine; the full suite alone: 497 passed. That Vitest run lost four files to worker
  start timeouts for the same reason, and passed whole when run alone (1719 at that commit).

No log statement was added or changed, so no PII in logs. No package was added. §3 was not touched: the hints, the
row height and pitch, the 44 px targets, the home page's code, the wordmark, filter values and URL parameters, the
detector's wording, `HelpMenu`, `HeaderActions`, the signed-in layouts, nginx, the CSP.

## 6. Help surfaces

| Phase | `helpContent.ts` | Manual (`public/user-manual/index.html`) | Tour |
|---|---|---|---|
| P1 | `listener-ai-labels`: new first step, "Lists show the label next to each track's title where the row has room: "Fully AI" or "AI-assisted". Chart rows and other narrow rows show the title only." | the same step in `#listener-ai-labels` | none |
| P2 | `discover-browse`: summary, first step, keyword "ai use"; `listener-ai-labels`: the tip names "AI use" | `#discover-browse` lede and step, `#listener-ai-labels` tip | `listenerTour.ts` step 1 |
| P3 | `catalog-home`: tip "Help is linked at the bottom of every page and in your account menu." | the same tip in `#catalog-home` | none |
| P4, P5 | no Help change (report and records) | | |

P1's step differs from a plain "lists show the label" because of D48-C2.

### O1. "AI label" strings that remain (the track's own label; not changed, flagged)

- `helpContent.ts`: the article title "What the AI label on a track means" (`listener-ai-labels`) and its keyword
  "ai label"; `discover-browse` keeps the keyword "ai label" beside the new "ai use", so a search for the old name
  still finds the page.
- Manual: the same title in the navigation, in the article's `h2`, and in five "Related" lines (lines 269, 454, 470,
  485, 502, 537, 696).
- `TrackRow.test.tsx:290`: the test title "starts with the AI label when known (D37 AI2) …".
- History only, in comments: `DiscoverPage.tsx:130`, `DiscoverPage.test.tsx:417`, `e2e/discover-ai-use.spec.ts:5`,
  `SeoQueries.cs:260`; and the Decisions Log rows for D37 and PD63.
- P1's commit title, "show the AI label as a tag in track rows", is the prompt's own wording.

## 7. Open items for Desktop

1. **D48-C2, the row tag on narrow rows.** Chart pages (at phone widths and from `page-lg`) and the home rails (at
   most widths) show no tag. Options: accept; a shorter tag; the tag on the creator line in narrow rows; a wider
   title column on chart pages.
2. **Sort moves when a filter is set (DA3).** Setting or clearing a filter reflows the filter row between four and
   five columns, and Sort jumps between the list header and the row. A cleaner rule that still meets PD88: Sort in
   the header row whenever the list has tracks, beside "Title" when filtered.
3. **Density is 10 rows at 1280×900** (11 before). PD40 allows 10; getting 11 back with Sort in the header needs a
   header control shorter than 44 px, which §3 rules out.
4. **O1:** whether the track's own label keeps the words "AI label" (list above).
5. **O2:** both filter hints are kept, as asked.
6. **Release pages have no row tag** (the payload has no `aiClassification`).
7. **P4:** the genre taxonomy and the duration backfill (§4).
8. **Beatport's and SoundCloud's footers and account menus were not verified** (their pages refuse automated
   fetches); someone with a browser can check them.
9. **"Account" opens Change password first (DA6).** `ChangePasswordPage` has no branch for an account without a
   password (a Google sign-up), and it is unchanged here. If such a listener should land elsewhere, the item needs
   another target (`LISTENER_ACCOUNT_PATH`).

## 8. Known gaps

- Playwright runs on the Vite dev server in Chromium only. The container query (D48-C2) was also checked in Firefox
  159 by hand (the stretched link still covers the whole row); WebKit was not available locally. A browser that
  still applies layout containment to `container-type` would limit the row's click area to the title's column.
- The Sort control is absent, from `page-lg`, during the first load of an unfiltered list (D48-C1).

## 9. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend
pnpm exec tsc -b && pnpm lint && pnpm test
pnpm build && node scripts/check-bundle-size.mjs
PLAYWRIGHT_PORT=5098 pnpm exec playwright test e2e/track-row-tag.spec.ts e2e/discover-ai-use.spec.ts \
  e2e/public-header-footer.spec.ts e2e/public-page-breakpoints.spec.ts
PLAYWRIGHT_PORT=5098 pnpm exec playwright test      # both projects, about 20 minutes
pnpm test:csp                                       # Docker running
```

By eye, signed out, at `/discover`:
- 1280 wide: four filters in one row; "20 tracks" and Sort in the list's header row; a tag after each title; a dash
  in an empty Genre or Length cell; the wordmark above the page's left edge; a line under "Discover" in the header.
- Choose a genre: Sort joins the filter row and the header says "Title".
- 360 wide: "Filters" opens a sheet with all five; rows keep their tag.
- The footer's first link is "Help"; signed in as a listener, the account menu lists Account, Help, Sign out.
