# Overnight prompt: Discover follow-ups (D49, 2026-12-07)

**Requester:** Phi · **Origin:** Code's D48 questions (`code-instructions-desktop-2026-12-07.md` §3), answered on the
Discover audit status page (rule 9), submitted 2026-12-07 02:47: PD96 (keep the row tag as built), PD97 (Sort always in
the list header), PD98 (rename the "AI label" Help article), PD100 (row tag on release pages); all as recommended; and 02:58: PD102 (GitHub go-ahead).
Facts read by Desktop from `main` `537ca9b`, 2026-12-07 02:55. · **Mode:** fully autonomous, no user present. Never
stop to ask. A STOP skips that phase and anything that depends on it: record why and continue.
**GitHub (PD102, Phi, status page 2026-12-07 02:58):** push this branch, open **one** PR, and merge it (merge commit)
once the 7 required checks pass, **only if** every suite in P4's self-check is green and no phase hit a STOP. Otherwise
push nothing and record "waiting for Phi". Never push to `main` directly, never force-push, never write a closing
keyword followed by `#<number>`. The go-ahead covers this branch only.

---

## 0. Before anything

### 0.1 Live-state check (STOP and report if it differs)
```bash
git status --short                                   # empty (two empty files .git/stale-*-desktop-2026-12-07 may exist: Desktop's, ignore them)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # both 537ca9b
git log --oneline -1 origin/main                     # "Merge pull request #68 from 471k/feat/discover-audit-fixes-2026-12-06"
gh pr list --state open                              # only Dependabot #56 and #63
```
If `main` moved past `537ca9b`, re-read every §1 fact on the new `main`, record the commit, and go on unless a fact no
longer holds (then STOP that phase only).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/discover-followups-2026-12-07`.

### 0.3 Baseline
Full suite, run **one after another, never side by side** (D48 gotcha): build, unit, integration (Docker),
`dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`),
`pnpm test:csp`, the entry-chunk budget. Expected on `537ca9b`: 2067 / 497 / 1732 / 278 / 14, lint 0 errors / 7
warnings, entry 296.4 KB of 325 KB. One red test → PD65 (rerun the suite once; a `main` worktree on another port is fine).
Still red → record and STOP. Run report: `docs/claude/run-report-discover-followups-2026-12-07.md`.

---

## 1. Facts (from `537ca9b`; re-read on the branch, live code wins)

| # | Fact | Where |
|---|---|---|
| F1 | `sortInHeader = !filtered && hasTracks`; `sortLeavesGrid = sortInHeader \|\| (!filtered && list.isLoading)` (D48-C1). The page-lg grid is `grid-cols-4` when `sortLeavesGrid`, else five columns; the grid's Sort cell (`data-testid="discover-grid-sort-cell"`) is `page-lg:hidden` when `sortLeavesGrid`. | `frontend/src/features/public/components/DiscoverPage.tsx:216-221, 258, 262` |
| F2 | The result line (count + chips) is `page-lg:hidden` when `sortInHeader`; the list wrapper gets `page-lg:mt-3` when `sortInHeader`. `headerStart` is passed only when `sortInHeader`: count + `<SortSelect id="discover-sort" … inline />`. Filtered, the header row shows `TrackList`'s own `aria-hidden` "Title". | `DiscoverPage.tsx:292, 309, 331-337`; `TrackList.tsx` |
| F3 | Sort ids: `discover-sort` (header), `discover-grid-sort` (grid: 800–1099 always, and from 1100 when filtered/empty/error), `discover-sheet-sort` (sheet below 800). Tests asserting the filtered case: `DiscoverPage.test.tsx:341-376`, `e2e/discover-ai-use.spec.ts:106, 120`; the 1280 header/chips check `e2e/public-page-breakpoints.spec.ts:147`. | as listed |
| F4 | Density at 1280×900: unfiltered 10 rows (guard at `public-page-breakpoints.spec.ts:140`, list top ≤ 306); filtered 9 rows (measured in D48, not guarded). With PD97 a filtered header row grows 28 px (25 → 53); Code's arithmetic says filtered stays at 9. | D48 run report §2.3; Code's instructions §3 Q2 |
| F5 | Help article `listener-ai-labels`, title "What the AI label on a track means" (`helpContent.ts:372`). Manual: TOC link (`index.html:269`), the section `h2` (`:502`), and five "Related" links (`:454, 470, 485, 537, 696`): 7 occurrences of the title. `relatedArticleIds` refer to it by id only. The anchor stays (PD98). | as listed |
| F6 | `PublicReleaseTrackResponse(Guid Id, string Title, string Slug, int? DurationMs, string? GeneratorName)`. `GetPublicReleaseHandler` loads tracks with `.Include(t => t.Provenance!).ThenInclude(p => p.Generator)`, so `t.Provenance.AiClassification` is already in memory. Chart rows map it as `AiClassification: t.Provenance?.AiClassification?.ToString()`. Frontend `PublicRelease.tracks` item type lacks the field. | `SynthCrate.Contracts/Responses/SeoResponses.cs:31`; `SynthCrate.Application/Seo/SeoQueries.cs:94-109`; `Charts/ChartQueries.cs:132`; `frontend/src/features/tracks/tracks.types.ts:337-347` |
| F7 | Row tag: `TrackRow.tsx:110` text column is a size container; the tag (`:117`, `data-testid="row-ai-tag"`) is `hidden @[9.5rem]:block` (shows when the column is ≥ 152 px, D48-C2, confirmed by PD96). Release page rows were not measured in D48. | `TrackRow.tsx`; D48 report §2.2 |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD96 | Keep the row tag as built: shown where the text column is ≥ 152 px; narrow rows show the title only; label stays in the toggletip. Confirms D48-C2. No code change. | Phi (status page, 2026-12-07 02:47) | P4 (record) |
| PD97 | Sort is always in the list header when the list has tracks; from 1100 px the filter row is always four filters. | Phi (status page, 2026-12-07 02:47) | P1 |
| PD98 | Rename the Help article about a track's classification so it no longer says "AI label"; anchor `listener-ai-labels` kept. | Phi (status page, 2026-12-07 02:47) | P2 |
| PD100 | Add `AiClassification` to `PublicReleaseTrackResponse` and show the row tag on release pages. | Phi (status page, 2026-12-07 02:47) | P3 |
| DB1 | **Filtered header:** filtered with tracks, `headerStart` = the "Title" label (`aria-hidden`, same classes as `TrackList`'s own) on the left and `SortSelect id="discover-sort"` on the right. The count stays on the result line with the chips (it's visible there when filtered). | Desktop spec (D49) | P1 |
| DB2 | **When the list has no tracks** (empty, error) from 1100 px there is no Sort control (nothing to sort). During any load the grid stays four columns from 1100 px (extends D48-C1 to filtered loads). Below 1100 px nothing changes. | Desktop spec (D49) | P1 |
| DB3 | **New article title:** "What “Fully AI” and “AI-assisted” mean" (typographic quotes; escape them as the file needs). | Desktop spec (D49) | P2 |

**Open (flag, never guess):** none for this run. The listener "Account" target (N7) is **not** in this run: all three
account pages ask for the current password, so Google-signup accounts can't use any of them (PD103: Desktop writes an
auth spec first).

## 3. Do not touch
The row tag's threshold and the toggletip (PD96); the filter hints (PD40); row height, the 56 px pitch, 44 px targets;
the unfiltered density guard (10, list top ≤ 306) unless P1 step 4 says so; the home page and its rails (PD94); the
account pages and the account menu (N9 pending); filter values and URL params; the detector's "AI involvement"
wording; nginx, CSP; `main` directly; `chore/extraction`, commit `c2508a9`; CD stays disabled; dormant modules (Billing
and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.

## 4. Constraints (restated)
No new npm or NuGet packages (flag, don't add). RTK Query for all data; no `useEffect` for data fetching (approved
exceptions: DOM listeners, `useHeaderFold`'s measurement). TypeScript strict, no `any`. C#: explicit types, no `var` for
non-obvious types; MediatR + FluentValidation, no logic in endpoints, a validator on every endpoint (no new endpoint
here; the release endpoint keeps its validator and its `AllowAnonymous` row). Public reads keep the catalog visibility
rule (`WherePubliclyVisible`); no `OwnershipGuard` change. Never log PII; no IPs in clear; no secrets in source; Serilog
structured logs only; no `console.log`. Tests ship with every change; build and test after each phase; never stack a
phase on a red build. Visibility classes last in `cn()`. Spacing numbers in this prompt are CSS box distances unless
they say "ink" (D48 lesson).

## 5. Do not build blind (elsewhere, not in this run)
The listener account page and OAuth-only account actions (PD103, auth/compliance spec first); genres (PD99, PD101: Desktop
spec first); the preview rendition, player and search (PD84–PD86 specs); BPM/key (PD87, waits on F12); widening chart
rows (PD96 chose not to).

---

## P1. Sort always in the header (PD97, DB1, DB2)

1. `DiscoverPage.tsx`: `sortInHeader = hasTracks` (filtered or not). From page-lg the filter grid is **always** four
   columns and its Sort cell always `page-lg:hidden` (with tracks, Sort is in the header; while loading the grid already
   has its final shape, extending D48-C1 to filtered loads; with no tracks there is nothing to sort, DB2). Drop
   `sortLeavesGrid` if it's no longer needed. The 800–1099 grid and the phone sheet stay exactly as they are.
2. `headerStart`: unfiltered as today (count + Sort). Filtered with tracks (DB1): `aria-hidden` "Title" + Sort, same
   `flex items-center justify-between gap-3`.
3. The result line keeps its D26/D48 rule: hidden from page-lg only when unfiltered with tracks (the count is in the
   header then); filtered, it stays (count + chips). The list wrapper's `page-lg:mt-3` applies whenever Sort is in the
   header; re-measure that the filter row to column-label gap is still ≥ 24 px (box) in both views.
4. Density at 1280×900 (`discoverDensity`): unfiltered must stay 10 (list top ≤ 306); filtered: measure. 9 → add a
   guard "filtered: at least 9" beside the existing one. Below 9 → record the numbers and STOP this step only (keep the
   change; Desktop takes it back to Phi).
5. Tests:
   - Vitest: filtered with tracks → Sort in the header (`discover-sort`), the grid Sort cell `page-lg:hidden`, header
     shows "Title"; filtered and empty → no `discover-sort`, grid four columns from page-lg; changing Sort in the
     filtered header updates `?sort=` and resets the page; ids stay unique (`:399`). Update `:341-376` to the new rule.
   - Playwright: `discover-ai-use.spec.ts:106, 120` → at 1100 and 1280 with a filter set, Sort is `discover-sort` in the
     header and the filter row is four controls in one row; `public-page-breakpoints.spec.ts:147` → filtered: chips line
     shows, header says "Title" and holds Sort; the filtered density guard; axe on `/discover` with a filter set.
6. Docs: `frontend.md` Discover section (Sort placement rule), ui-reference §11 status line.

**Help (definition of done):**
- `helpContent.ts` `discover-browse` step: "…Change the order with Sort, above the list on a computer, or in
  \"Filters\" on a phone…" already true in both views: check the wording and leave it if it holds; record.
- Manual `#discover-browse`: the same check.
- Tours: none.
State "No Help change" in the run report if nothing needed editing, with the sentence you checked.

**Benchmark:** Beatport's track lists keep "Sort By" in the same place whatever filters are set; a control that moves
when the visitor filters breaks the expectation peers set (ui-reference §11).
**Commit:** `feat(public): keep Discover's sort in the list header when filters are set`.

## P2. Rename the classification article (PD98, DB3)

1. `helpContent.ts:372` `title` → DB3. Keep `id: "listener-ai-labels"` and every `relatedArticleIds` entry. Update the
   article's `keywords` to include "fully ai", "ai-assisted", "ai label" (so the old name still finds it).
2. Manual `index.html`: the TOC link (`:269`), the section `h2` (`:502`) and the five "Related" link texts (`:454, 470,
   485, 537, 696`) → DB3's words. Anchors unchanged.
3. Grep `frontend/src`, the manual and tours for any remaining user-facing "AI label"; list what you find and change
   only what names this article or the track's label. Code comments and test names can stay.
4. Tests: the Help search test (if one exists) finds the article by "AI label" and by "Fully AI"; any test that asserts
   the old title.

**Help (definition of done):** this phase **is** the Help change: `helpContent.ts` `listener-ai-labels` title and
keywords; the manual's 7 occurrences; tours: none mention the title (check `listenerTour.ts` and record).
**Benchmark:** Traxsource labels each track's origin in words ("Human-Made", "AI-Assisted") rather than calling it a
label; one term per concept across UI and Help.
**Commit:** `docs(help): rename the AI classification article to the labels it explains`.

## P3. Row tag on release pages (PD100)

1. Contracts: `PublicReleaseTrackResponse(…, string? GeneratorName, string? AiClassification = null)` (append, with a
   default, so existing callers compile; record if you prefer positional without a default).
2. `GetPublicReleaseHandler`: pass `t.Provenance?.AiClassification?.ToString()` (same mapping as `ChartQueries.cs:132`).
   No new query, no new `Include`.
3. Frontend: `PublicRelease.tracks` item gains `aiClassification: AiClassification | null` (the same type the catalog
   row uses); the release page passes it to `TrackRow` (it already renders rows through `TrackRow`; check
   `PublicCatalogPages.tsx`).
4. Measure the release page's text column at 360 / 390 / 414 / 800 / 1100 / 1280 and add a row to D48's table in the run
   report (the tag shows only where the column is ≥ 152 px, PD96).
5. Tests:
   - Integration: the public release endpoint returns `aiClassification` "FullyAi" / "AiAssisted" / null per track;
     a hidden or taken-down track still doesn't appear (visibility rule unchanged).
   - Vitest: the release page renders the tag for a classified track and none for null.
   - Playwright: on a release page at 1280 the tag shows when the column is wide enough (per step 4); axe stays green.
6. Docs: `frontend.md` "Track lists" (release rows now carry the label); `backend.md` if it lists the public release
   payload.

**Help (definition of done):**
- `helpContent.ts` `listener-ai-labels` step about lists ("where the row has room"): add release pages to the places it
  shows, if the step names places; else no change, and record the sentence.
- Manual `#listener-ai-labels`: the same.
- Tours: none.
**Benchmark:** a label means the same on every list (Traxsource shows its origin icon on chart, release and search rows
alike).
**Commit:** `feat(catalog): show the AI label on release pages`.

## P4. Records and close
- Decisions Log rows: PD96–PD103 (Phi, status page, 2026-12-07 02:47 and 02:58; PD99, PD101 and PD103 "carried out by a later spec"),
  DB1–DB3 (Desktop spec, D49), plus any Code decision. Mark D48-C2 "confirmed by Phi (PD96)" and DA3 "extended by PD97".
- Run report: phases, measurements (P1 gap and density in both views, P3 release column widths), tests (counts), Help
  surfaces, open items, local verify commands. Copy this prompt to `docs/claude/overnight-prompt-discover-followups-2026-12-07.md`.
- Commit: `docs(claude): record PD96-PD103 and the D49 run`.
- Final self-check (suites one after another): clean build; all suites green; `dotnet format --verify-no-changes`;
  `tsc -b`; lint 0 errors; entry chunk under budget; no drift into §3; no PII in logs; Help updated or "No Help change"
  stated per phase.
- `claude-shared\handoffs\code-report-discover-followups-2026-12-07.md` (README row verbatim in it), refreshed handoff,
  `log.md` lines.

## P5. GitHub (PD102)
Run only if every suite in P4's self-check is green, and no phase hit a
STOP. Then: `git push -u origin feat/discover-followups-2026-12-07`; one PR (body: P1–P4, Help surfaces, measurements,
PD/DB rows, your session's attribution lines; no closing keywords); wait for the 7 required checks; green → `gh pr
merge --merge`; red → one rerun of a flaky job at most, otherwise leave the PR open for Phi. After the merge: post-merge
CI and CodeQL on `main` (`gh run list --commit` needs the full SHA); `git checkout main && git pull --ff-only`;
`git branch -d` the local branch; record PR, merge commit and checks in the code report and handoff.
