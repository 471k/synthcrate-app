# Overnight run: D49 then D50, one session (2026-12-07)

**Requester:** Phi, 2026-12-07 03:16: "merge them together and run as intended overnight; I won't be here."
**Mode:** fully autonomous, no user present. Never stop to ask. This file holds the two prompts in full, unchanged
except where §R below overrides them. Run Part A (D49), then Part B (D50), in one session, without pausing between them.

## §R. Run rules for the whole night (these win over anything below)

1. **Order.** Part A first, to the end of its P5 (GitHub, PD102). Then Part B from its §0.
2. **Part B needs Part A merged.** Part B's §0.1 expects `origin/main` to be the merge of
   `feat/discover-followups-2026-12-07`. If Part A did not merge (a STOP, a red suite, red checks), **skip Part B
   entirely**: record "D50 not started: D49 not merged" and go to step 5. Don't build D50 on D49's local branch.
3. **STOPs stay local to their part.** A STOP in a Part A phase skips what depends on it, as Part A says; Part A then
   doesn't merge (PD102 requires no STOP), so rule 2 applies.
4. **Baselines.** Part A runs its §0.3 baseline. Part B runs its own §0.3 on the new `main` after Part A's merge: its
   expected numbers are Part A's final numbers. Suites always one after another, never side by side.
5. **Records at the end of the night.** Each part writes its own run report, Decisions Log rows, prompt copy and
   `claude-shared\handoffs\code-report-…` as it says. Then **one** combined `claude-shared\handoffs\code-instructions-desktop-2026-12-07b.md`
   (what ran, what merged, what didn't and why, questions for Phi, README rows verbatim), **one** handoff refresh and the
   `log.md` lines. The two prompt files this one combines stay where they are; copy this file too, to
   `docs/claude/overnight-prompt-d49-d50-2026-12-07.md`, in Part B's records commit (or Part A's if Part B is skipped).
6. **GitHub.** Part A per PD102, Part B per PD109: each its own branch, its own PR, merged on the 7 required checks only
   if green with no STOP. Nothing else on GitHub (Dependabot #56/#63 untouched).
7. **Time.** If the session is about to end before Part B finishes, stop at the end of the current phase with its
   commit made, write the records of rule 5 saying where it stopped, and don't push Part B.

---

# Part A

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

---

# Part B

# Overnight prompt: genres, families and sub-genres (D50, 2026-12-07)

**Requester:** Phi · **Origin:** D48 P4 (no genre exists, creators can't choose one) and Phi's answers on the status
page: PD99 (a fixed, seeded, admin-managed list), PD101 (genre required for new publishes; reminder on published tracks
without one), PD104 (electronic only, Beatport-style), PD105 (one level of sub-genres), PD106 (missing genres through
Contact), PD107 (only admins change a published track's genre), PD108 (the list in the spec, approved 2026-12-07 03:11), PD109 (GitHub go-ahead).
**The full design is the spec** `claude-shared\handoffs\desktop-spec-genres-2026-12-07.md` (revision 2): this prompt
says what to build in which order; the spec's §1 facts, §3 decisions GS1–GS9 (with GS7b) and §4 layer details are part
of this prompt. Facts read by Desktop from `main` `537ca9b`, 2026-12-07 03:25. · **Mode:** fully autonomous, no user
present. Never stop to ask. A STOP skips that phase and anything that depends on it: record why and continue.
**Run order:** after **D49** has merged (`feat/discover-followups-2026-12-07`); D50 touches the same Discover, Help and
manual files.
**GitHub (PD109, Phi, status page 2026-12-07 03:14):** push this branch, open **one** PR, and merge it (merge commit)
once the 7 required checks pass, **only if** every suite in P6's self-check is green and no phase hit a STOP. Otherwise
push nothing and record "waiting for Phi". Never push to `main` directly, never force-push, never write a closing
keyword followed by `#<number>`. The go-ahead covers this branch only.

---

## 0. Before anything

### 0.1 Live-state check (STOP the whole run and report if it differs)
```bash
git status --short                                   # empty (Desktop's two empty .git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # equal
git log --oneline -1 origin/main                     # "Merge pull request #… from 471k/feat/discover-followups-2026-12-07"
gh pr list --state open                              # only Dependabot #56 and #63
```
If D49 hasn't merged, STOP the run: report and do nothing else. Record the commit you start from.

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/genres-2026-12-07`.

### 0.3 Baseline
Full suite, **one after another, never side by side**: build, unit, integration (Docker), `dotnet format
--verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the
entry-chunk budget. Expected: D49's final numbers from its code report. One red test → PD65 (one full rerun, a `main`
worktree on another port is fine). Still red → STOP. Run report: `docs/claude/run-report-genres-2026-12-07.md`.

---

## 1. Facts
Spec §1 (G1–G8) plus these, all read on `537ca9b` (re-read on your branch; live code wins):

| # | Fact | Where |
|---|---|---|
| F1 | `GET /api/v1/genres` (home's list, ≥ 3 visible tracks) and `GET /api/v1/genres/{slug}` (genre page) are anonymous, `public-read`. The new options list therefore lives at **`GET /api/v1/catalog/genres`**. | `SynthCrate.API/Endpoints/SeoEndpoints.cs:28-29` |
| F2 | `GetPublicGenreHandler` finds any genre by slug and lists visible tracks `WHERE GenreId == genre.Id` (50, newest first). | `SynthCrate.Application/Seo/SeoQueries.cs:119-137` |
| F3 | `CatalogChangeEffects` computes the affected genre slugs from the tracks' **current** `GenreId` (`:60-62`). Check whether it runs before or after an edit; a genre change must invalidate the old and the new family. | `SynthCrate.Application/Catalog/CatalogChangeEffects.cs` |
| F4 | `CreatorTrackPage` (127 lines): a "Publish" card with the button `disabled={publishState.isLoading \|\| track.status !== "Processed"}` and a "Publishing unlocks when…" line; no title or genre form on the page. | `frontend/src/features/tracks/components/CreatorTrackPage.tsx:47-120` |
| F5 | AllowAnonymous Exceptions table. | `docs/claude/architecture.md:282` |
| F6 | `UpdateTrackCommand` is not `IAuditableCommand`. | `Application/Catalog/Commands/CreatorCatalogCommands.cs:133` |
| F7 | Help ids: `creator-upload-track` (`helpContent.ts:442`), `admin-ai-provenance` (`:479`, the pattern for a new `admin-genres`), `discover-browse`; creator tour step 2 talks about publishing (`tours/creatorTour.ts:15`); admin tour `tours/adminTour.ts`. | as listed |

## 2. Decisions
PD99, PD101, PD104–PD108 (Phi, status page, 2026-12-07) and GS1–GS9 with GS7b (Desktop spec, revision 2): see the
spec §3 and its header. In short: families and one level of sub-genres; track `GenreId` (family, required to publish)
+ `SubGenreId` (optional, of that family); `IsActive` instead of delete; slugs permanent, sub-genre slugs prefixed with
the family; alphabetical; Discover lists families with ≥ 1 visible track; genre page `?sub=`; no sub-genre pages
(404); publish rule in `Track.Publish`; update contract with no defaults; after first publish creators may only fill an
empty genre/sub-genre (422 "To change the genre of a published track, contact us."), admins change anything, audited;
My Tracks reminder; contact route for missing genres.
**Open (flag, never guess):** none. If a GS decision can't be built as written, build the nearest thing, record it as a
Code decision (D50-Cn) and list it for Desktop.

## 3. Do not touch
Chart computation and chart types (`GenreTop100` stays per family; no sub-genre charts); the home page's genre list and
its ≥ 3 rule (`GET /api/v1/genres`); the genre sitemap rule; Discover's filter count (no sub-genre filter on Discover);
row height, 44 px targets, the density guards; the account pages (PD103 spec pending); provenance and the AI-only rule;
nginx, CSP; `main` directly; `chore/extraction`, commit `c2508a9`; CD stays disabled; dormant modules (Billing and
Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.

## 4. Constraints (restated)
No new npm or NuGet packages (flag, don't add). EF Core only; one migration, reviewed SQL. RTK Query for all data; no
`useEffect` for data fetching. TypeScript strict, no `any`. C#: explicit types, no `var` for non-obvious types; MediatR +
FluentValidation, no logic in endpoints, **a validator on every endpoint** (new ones included). **Every endpoint
`.RequireAuthorization("<Policy>")`**: admin genre endpoints `AdminOnly`; the creator track endpoints keep
`CreatorAndAbove`; `GET /api/v1/catalog/genres` is anonymous → **add its AllowAnonymous Exceptions row** (read-only, no
PII, `public-read` rate limit, no user input). **`OwnershipGuard` / `CatalogOwnershipGuard`** on track writes unchanged,
with the 404 integration test for another creator setting a genre. No `IgnoreQueryFilters()`. Never log PII (genre ids
and slugs only); no IPs in clear; no secrets; Serilog structured logs only; no `console.log`. Tests ship with every
change; build and test after each phase; never stack a phase on a red build.

## 5. Do not build blind
Spec §6: sub-genre filter on Discover, sub-genre pages and charts, two sub-genres per track, tags, merging genres, a
"suggest a genre" form, non-electronic families, DDEX genre mapping, audio-based genre detection.

---

## P1. Domain, database, seed (spec §4.1, GS1–GS4)
1. `Genre`: `IsActive` (default true), `Rename`, `SetActive`; families vs sub-genres via `ParentGenreId` (one level).
2. `GenreSeed` with fixed GUIDs; `GenreSlug.From(name)` (application layer) with unit tests; sub-genre slug = family slug
   + `-` + sub-genre slug.
3. `GenreConfiguration`: `IsActive`, index `ix_genres_is_active_name`, `HasData` with the **PD108 list** (spec §4.1,
   15 families, 37 sub-genres; families first).
4. `Track.SubGenreId` (FK Restrict, index `ix_tracks_sub_genre_id`); `Track.Edit(title, genreId, subGenreId, now)`;
   `Track.Publish` throws "Before publishing, choose a genre." when `GenreId` is null (GS6). List every caller of
   `Publish` and confirm restore/unhide paths don't call it.
5. Migration `AddGenreIsActiveSubGenreAndSeed`; review the SQL (no data loss, `tracks` only gains the column); apply on
   an empty and a populated local database.
6. Tests: unit (slug helper, `Publish` with/without genre, `Rename`/`SetActive`); integration (migration applies, 52 rows
   with correct parents).
**Help:** no Help change in this phase (no user surface yet). **Benchmark:** Beatport's genre list grows by adding
genres with their own pages and charts; slugs that never change keep those pages' links stable.
**Commit:** `feat(catalog): seed the electronic genre list with sub-genres`.

## P2. API (spec §4.2, GS5, GS7, GS7b, GS9)
1. `GET /api/v1/catalog/genres` (`GetGenreOptionsQuery`): families with `visibleTrackCount` and their sub-genres,
   alphabetical, active and inactive (the client filters); AllowAnonymous row.
2. Admin `GET/POST/PUT /api/v1/admin/genres` (`AdminOnly`, `IAuditableCommand` `genre.created` / `genre.updated`),
   validators per the spec; 409 duplicate name in the same family (`ConflictException`), 404 unknown id; no delete.
3. `CreateTrackRequest` / `UpdateTrackRequest`: `GenreId`, `SubGenreId` without defaults (GS7); validation of family,
   sub-genre-of-family, inactive only when kept; GS7b after first publish (fill empty only for non-admins; 422 message
   as specified); `UpdateTrackCommand` becomes `IAuditableCommand` (`track.updated`) (GS9).
4. `GET /api/v1/genres/{slug}`: 404 for a sub-genre slug; optional `?sub=` (validator: ≤ 120, must be a sub-genre of
   this family, else 422); response gains `subGenres` with visible counts.
5. `CatalogChangeEffects`: old and new family invalidated on a genre change (F3).
6. Tests (integration): every case in spec §4.4's integration list, including **another creator → 404**, admin policy
   403/401, the GS7b matrix, title-only updates no longer clearing the genre (the client must send it), the publish
   422, already-published tracks untouched, `?sub=` and the sub-genre 404, audit rows.
**Help:** no Help change in this phase (API only; P3–P5 carry the user surfaces). **Benchmark:** Beatport accepts genre
changes after release only through a request (MN2S), the model for GS7b.
**Commit:** `feat(catalog): genre options, admin genre endpoints and the genre rules on tracks`.

## P3. Creator surfaces (spec §4.3, GS7b, GS8)
1. RTK: `getGenreOptions`; `updateTrack` sends `{ id, title, genreId, subGenreId }`; `createTrack` unchanged in the UI
   (genre is set on the track page).
2. `CreatorTrackPage`: a "Track details" card above "Publish" with Genre (families) and Sub-genre (from the chosen
   family; hidden when none), helper texts per the spec (Required to publish; Contact link for missing genres);
   read-only filled fields after first publish with the contact sentence; Save button; loading, error-with-retry and
   empty states. Publish: disabled with "Choose a genre to publish." when `genreId` is null (keep the existing status
   condition).
3. My Tracks (`CreatorCatalogPage`): "Choose a genre" link on published tracks with no genre (accessible name "Choose
   a genre for {title}", 44 px), deep-linking to the field.
4. Tests: Vitest for both pages (states, payloads, read-only after publish, reminder); Playwright: creator picks House ›
   Deep House, publishes, the track shows "House" on Discover and on `/genre/house`; axe on the track page.
**Help (definition of done):** `helpContent.ts` `creator-upload-track` gains the genre step ("Choose a genre, and a
sub-genre if you like, on the track's page. You need a genre to publish. After publishing, contact us to change it.");
a creator FAQ entry "Why does My Tracks say Choose a genre?"; manual `#creator-upload-track` and the FAQ the same;
`tours/creatorTour.ts` step 2 adds "choose a genre" to the publish requirements.
**Benchmark:** Bandcamp and SoundCloud ask for the genre from a fixed list at upload; Beatport requires one primary genre
per track.
**Commit:** `feat(tracks): choose a genre and sub-genre before publishing`.

## P4. Admin genres page (spec §4.3)
1. `/platform/genres` (`GenresAdminPage`, modelled on `AiGeneratorsAdminPage`): families with their sub-genres; Add
   genre, Add sub-genre (per family), Rename, Deactivate/Reactivate (confirmation saying tracks keep it); Tracks and
   Visible tracks counts; empty, loading, error states. Nav item "Genres" in `AdminLayout` (`tourId: "admin-genres-nav"`).
2. Admins changing a published track's genre: reuse the creator track page as admin (the guard lets admins through);
   check the read-only rule doesn't apply to admins.
3. Tests: Vitest (states, dialogs, validation messages); Playwright: admin adds a sub-genre, deactivates it, the creator
   picker no longer offers it, a track that had it keeps it; axe on the page.
**Help (definition of done):** new `helpContent.ts` article `admin-genres` (families and sub-genres, add, rename,
deactivate, slugs never change, changing a published track's genre); manual `#admin-genres`; `tours/adminTour.ts` step
on `admin-genres-nav`.
**Benchmark:** B2B back-offices manage reference lists with deactivate instead of delete and an audit trail (as the
existing AI generators page does).
**Commit:** `feat(platform): manage genres and sub-genres`.

## P5. Listener surfaces (GS5)
1. Discover's Genre filter reads `getGenreOptions` and lists families with `visibleTrackCount ≥ 1` (the select's
   options; value and URL param unchanged). Re-run the density guards (unfiltered ≥ 10, filtered ≥ 9).
2. Genre page: "Sub-genre" select (`?sub=`) when the family has sub-genres with visible tracks; URL state; empty state
   for a sub-genre with no tracks; `noindex,follow` on `?sub=` views (as Discover's filtered views).
3. Track page: "House › Deep House" where the genre shows today (sub-genre only when set).
4. Tests: Vitest (Discover options filtering, genre page filter states); Playwright (genre page filter, track page
   line); axe on `/genre/house?sub=house-deep-house`.
**Help (definition of done):** `discover-browse`: "The Genre filter lists the genres that have tracks."; the genre
page's article (or `catalog-home` if there is none; record which): the sub-genre filter; manual the same; tours: none.
**Benchmark:** Beatport's genre pages filter by sub-genre (ui-reference §11).
**Commit:** `feat(public): genre filter from the managed list and sub-genre filtering on genre pages`.

## P6. Records and close
- Decisions Log rows: PD99, PD101, PD102–PD109 (Phi, status page, 2026-12-07), GS1–GS9 and GS7b (Desktop spec), plus
  Code decisions (D50-Cn). AllowAnonymous row for `GET /api/v1/catalog/genres`.
- `backend.md` / `database.md` / `frontend.md`: genres (model, endpoints, rules, pages).
- Run report: phases, the migration SQL summary, the `Publish` caller list, the API contract change (GS7), tests
  (counts), Help surfaces, open items, local verify commands. Copy this prompt to `docs/claude/overnight-prompt-genres-2026-12-07.md`.
- Commit: `docs(claude): record the genre decisions and the D50 run`.
- Final self-check (suites one after another): clean build, all green, format, `tsc -b`, lint 0 errors, entry chunk
  under budget, migration reviewed, no drift into §3, no PII in logs, Help updated in P3–P5.
- `claude-shared\handoffs\code-report-genres-2026-12-07.md` (README row verbatim in it), refreshed handoff, `log.md`
  lines.

## P7. GitHub (PD109)
Only if every suite in P6's self-check is green and no phase hit a
STOP: push, one PR (body: P1–P6, the migration, the API change, Help, PD/GS rows, your session's attribution lines; no
closing keywords), wait for the 7 required checks, green → `gh pr merge --merge`; red → one rerun of a flaky job at
most, else leave it open for Phi. After the merge: post-merge CI and CodeQL (full SHA for `gh run list --commit`),
`git pull --ff-only`, `git branch -d`; record PR, merge commit and checks in the code report and handoff.
