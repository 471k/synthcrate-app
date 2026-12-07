# Overnight prompt: Discover audit fixes (D48, 2026-12-06)

**Requester:** Phi · **Origin:** Desktop's Discover UI/UX audit of 2026-12-06 (screenshot of `/discover` signed in as a
listener, checked against `main` `1359890`) and Phi's answers on the Discover audit status page, submitted
2026-12-06 21:13: PD88–PD92 (all as recommended), and 21:43: PD94 (Discover gets no rails) and PD95 (GitHub go-ahead). Facts read by Desktop from `main` `1359890`, 2026-12-06 21:20.
· **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that phase and anything that depends on
it: record why and continue.
**GitHub (PD95, Phi, status page 2026-12-06 21:43):** push this branch, open **one** PR, and merge it (merge commit) once
the 7 required checks pass, **only if** every local suite in P5's self-check is green and no phase hit a STOP. Otherwise
push nothing and record "waiting for Phi". Never push to `main` directly, never force-push, never write a closing
keyword followed by `#<number>`. The go-ahead covers this branch only.

---

## 0. Before anything

### 0.1 Live-state check (STOP and report if it differs)
```bash
git status --short                                   # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # both 1359890
git log --oneline -1 origin/main                     # "Merge pull request #67 from 471k/fix/clock-sweep-redis-2026-12-05"
gh pr list --state open                              # only Dependabot #56 and #63
```
If `main` moved past `1359890`, don't STOP: re-read every file in §1 on the new `main`, record the commit, and go on
unless a §1 fact no longer holds (then STOP that phase only).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/discover-audit-fixes-2026-12-06`.
`git config core.hooksPath .githooks` if not set.

### 0.3 Baseline
Full suite: build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright
both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the entry-chunk budget. Expected on `1359890`:
2067 / 497 / 1707 / 246 / 14, lint 0 errors / 7 warnings, entry 296.3 KB of 325 KB. Red → record and STOP.
Run report: `docs/claude/run-report-discover-audit-fixes-2026-12-06.md`.

---

## 1. Facts (from `1359890`; re-read on the branch, live code wins)

| # | Fact | Where |
|---|---|---|
| F1 | `Cell` renders an empty `<span>` when `genreName` or `durationMs` is null, so a row shows blank Genre/Length cells under their headers. `TrackList` only renders the columns its page passes (`columns`, default genre, released, length), so a release page's tracks don't show those columns at all. | `features/tracks/components/catalog/TrackRow.tsx` (`Cell`); `TrackList.tsx`; `trackListContext.ts` |
| F2 | `RowProvenance` is a 44 px icon button (`Sparkles`) before the title; the classification (`CLASSIFICATION_LABELS`: `FullyAi` "Fully AI", `AiAssisted` "AI-assisted") shows only inside its toggletip. It renders nothing when `generatorName` is null. Every row on Discover shows the same icon. | `RowProvenance.tsx`; `features/tracks/provenanceParts.ts:49-52` |
| F3 | Discover's filter group is one `grid` of five `FilterSelect`s: Genre, Made with (hint "The AI tool the creator used."), Vocals, AI label (inline hint "From the creator's declaration.", D37-C1), Sort (`allLabel={null}`, options Newest first / Oldest first / Title A–Z). From `page-lg`: `grid-cols-[repeat(4,minmax(0,1fr))_minmax(10rem,auto)]` (D37 AI4). Below `page-md` the same selects sit in the "Filters" bottom sheet. | `features/public/components/DiscoverPage.tsx:62-108, 196-243` |
| F4 | Unfiltered, from `page-lg`, the count sits in the list's header row (`TrackList headerStart`, D26 DP13, `text-xs font-medium text-foreground`) and the standalone result line is `page-lg:hidden`. The header row is `hidden … page-lg:flex`, `px-3 pb-2 text-xs font-medium text-muted-foreground`, column labels `aria-hidden`. | `DiscoverPage.tsx:247, 271-273`; `TrackList.tsx` |
| F5 | Measured on Desktop's 1920×1115 screenshot (unfiltered, 1 track): the AI label hint's text ends 8 px under its select and **15 px above the "Genre" column label**, at nearly the same x (1120 vs 1124), so it reads as that column's caption. Vertical gaps from the site header down: 32, 16, 21, 6, 8, 15, 10, 9 px. | Desktop audit |
| F6 | Density guard: `e2e/public-page-breakpoints.spec.ts:134-137` "at 1280x900 rows are 56 px plus the hairline and at least 11 of 20 sit above the fold" (PD40: 11, or at least 10, recorded). | as listed |
| F7 | Subtitle: "Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals." (UX8 placeholder). Meta description: `ROUTE_META["/discover"].description` "Browse every track on SynthCrate: filter by genre, AI generator or vocals." | `DiscoverPage.tsx:213-215`; `shared/seo/siteRoutes.ts:41-44` |
| F8 | "AI label" as the **filter** name appears in: `DiscoverPage.tsx` (label, chip `AI label: …`), `DiscoverPage.test.tsx`, `tracks.types.ts:396` (comment), `e2e/discover-ai-label.spec.ts`, `e2e/public-page-breakpoints.spec.ts:77-94`, `SeoQueries.cs:262` (`.WithMessage("Unknown AI label filter.")`), `helpContent.ts:172, 175, 382`, `tours/listenerTour.ts:10`, manual `#discover-browse` (lines ~458, 464) and `#listener-ai-labels` tip (~514). "AI label" as the **track's own label** (Help article title "What the AI label on a track means", `TrackRow.test.tsx:213`, manual links) is a different use: see O1. | grep on `1359890` |
| F9 | Public header: `<div className="flex items-center justify-between px-4 py-1.5">` full width; content uses `PublicCatalogLayout` `wide` = `mx-auto w-full max-w-6xl … px-4`. Active nav: `navClass` = `font-medium text-foreground` vs `text-muted-foreground`, no other indicator. Avatar circle: raw `bg-violet-600/20 border-violet-500/40 text-violet-800 dark:text-violet-300 … group-hover:bg-violet-600/30` (44 px button around a 32 px circle). | `PublicPageHeader.tsx:85-105, 159-161, 176-185`; `PublicCatalogLayout.tsx:13-16` |
| F10 | Account menu: email, "Dashboard" (`getRoleRedirectPath(role)`), Sign out. For a listener `getRoleRedirectPath` is `/discover`, so "Dashboard" opens the page they're usually on. Account pages exist under `account/change-password`, `account/change-email`, `account/delete`. | `PublicPageHeader.tsx:107-138`; `app/router.tsx:40-50, 279-293` |
| F11 | No Help entry on public pages: `PublicPageHeader` has no `HelpMenu`/`HeaderActions`; `SiteFooter` links Privacy, Terms, (Refund when billing is on), Contact. `HelpMenu` lists no articles when signed out (`if (!role) return []`) and runs the role's onboarding tour, so it can't be dropped into the public header as is. The user manual is public at `/user-manual/index.html` and its "Everyone" articles serve signed-out visitors. | `PublicPageHeader.tsx`; `shared/components/SiteFooter.tsx`; `features/help/components/HelpMenu.tsx:53-70`; `AiDetectionPanel.tsx:4` |
| F12 | Select chevron: `ChevronDown className="h-4 w-4 opacity-50 …"`: rendered (135,132,131), the only neutral grey on a page whose greys are violet-tinted (muted text 187,179,196; rules 135,122,147). | `shared/components/ui/select.tsx:27`; Desktop pixel sampling |
| F13 | The published demo track "EF10 check track" (creator Cato Demo, 2 Dec 2026) has no genre and no duration on Discover. | Desktop screenshot |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD88 | Sort moves out of the filter row into the list header, right-aligned beside the count. Supersedes D37 AI4's row of five. | Phi (status page, 2026-12-06 21:13) | P2 |
| PD89 | Interim subtitle: "Browse every track on SynthCrate. Filter by genre, AI tool, vocals or AI use." Meta description to match. Marketing replaces it later (UX8). | Phi (status page, 2026-12-06 21:13) | P2 |
| PD90 | Each row shows a small text tag "Fully AI" / "AI-assisted" beside the title; the sparkle toggletip stays. Changes D24 DP6 / ui-reference §15. | Phi (status page, 2026-12-06 21:13) | P1 |
| PD91 | The Discover filter is renamed "AI use". Values stay Fully AI / AI-assisted; the detector keeps "AI involvement". Reverses PD63. | Phi (status page, 2026-12-06 21:13) | P2 |
| PD92 | The public header's inner content takes the page content's max width; its background stays full width. | Phi (status page, 2026-12-06 21:13) | P3 |
| PD94 | Discover stays the full, filterable catalog; the home page stays the store front with the rails. Replaces PD93 (suspended: its question wrongly said staff picks didn't exist). No code change. | Phi (status page, 2026-12-06 21:43) | P5 (record only) |
| PD95 | GitHub: push, one PR, merge on the 7 required checks if everything is green and nothing stopped. | Phi (status page, 2026-12-06 21:43) | P6 |
| DA1 | **Empty cells:** a column the list shows but the row has no value for renders `—` (`aria-hidden="true"`) plus `<span className="sr-only">{label}: not set</span>`. Never a default, never a guess. | Desktop spec (D48) | P1 |
| DA2 | **Row tag:** a `Badge`-like `<span>` (text-xs, `rounded-full`, `border`, muted tokens, no colour-only meaning) after the title on the title line, `shrink-0`, only when `aiClassification` is known; it never wraps the title onto two lines (title keeps `truncate`; the tag stays visible). Row height and the 56 px pitch don't change. Shown in `table` and `compact` rows, on every surface that uses `TrackRow`. | Desktop spec (D48) | P1 |
| DA3 | **Sort placement:** from `page-lg`, Sort renders in the list header row's first cell, right-aligned after the count (`headerStart` becomes count + Sort). Below `page-lg`, and whenever the list header isn't shown (filtered view, empty, error, loading), Sort stays where it is today (tablet grid, phone sheet, filtered result line). The page-lg filter grid becomes `grid-cols-4`. The Sort control keeps its visible label (inline "Sort" `Label` before the trigger) and its 44 px target. | Desktop spec (D48) | P2 |
| DA4 | **Hint-to-header spacing:** at least 24 px between the bottom of the filter row (hints included) and the column-header text, by whatever P2 step 1 leaves (the taller header row usually does it); else `page-lg:mt-*` on the list wrapper. | Desktop spec (D48) | P2 |
| DA5 | **Help on public pages:** a "Help" link to `/user-manual/index.html` in `SiteFooter` (every public page, signed in or out) and a "Help" item in the account menu (all roles). No `HelpMenu` in the public header (F11). | Desktop spec (D48) | P3 |
| DA6 | **Listener account menu:** for `listener`, "Dashboard" (which is `/discover`) is replaced by "Account" → `/account/change-password` (or the first account page a listener can open; record which). Other roles keep "Dashboard". | Desktop spec (D48) | P3 |
| DA7 | **Active nav:** the `aria-current` item gets a 2 px bottom indicator in the primary token (`after:` pseudo-element or `border-b-2`), inside the 44 px target; colour and weight stay. | Desktop spec (D48) | P3 |

**Open (flag, never guess):**
- **O1:** whether the track's own label ("What the AI label on a track means", the row/track-page wording) should also
  become "AI use". PD91 covers the **filter** only. Rename only the filter occurrences in F8; leave the track-level
  wording and list every remaining "AI label" string in the run report for Desktop.
- **O2:** the "Made with" and "AI label" hints. PD40 decided "keep the hint"; the audit suggested dropping them once the
  row tag exists. Keep both hints as they are.

## 3. Do not touch
The filter hints (PD40, O2); row height and the 56 px pitch; 44 px targets; the density guard's threshold (F6) unless
P2 step 4 says so; the home page and its rails (PD94: Discover stays the full catalog, no rails); the wordmark;
filter values and URL params (`classification=FullyAi|AiAssisted` stays); the detector's "AI involvement" wording;
`HelpMenu`, `HeaderActions` and the signed-in layouts; nginx, CSP; `main` directly, pushes, PRs, merges;
`chore/extraction`, commit `c2508a9`; CD stays disabled; dormant modules (Billing and Subscriptions, PromoCodes,
Referrals, payment plumbing) stay off.

## 4. Constraints (restated)
No new npm or NuGet packages (flag any you think you need, don't add). RTK Query for all data; no `useEffect` for data
fetching (approved exceptions: DOM listeners, `useHeaderFold`'s measurement). TypeScript strict, no `any`. C#: explicit
types, no `var` for non-obvious types; MediatR + FluentValidation, no logic in endpoints, a validator on every endpoint;
every endpoint `.RequireAuthorization("<Policy>")` or an AllowAnonymous Exceptions row (no new endpoint is expected in
this run). `OwnershipGuard` and its 404 integration test on owned writes and non-public reads (none expected here).
Never log PII; no IPs in clear; no secrets in source; Serilog structured logs only; no `console.log`. Tests ship with
every change; build and run the relevant tests after each phase; never stack a phase on a red build. Visibility classes
last in `cn()`. 44/46 px are project targets, never called WCAG. Working-tree docs are CRLF.

## 5. Do not build blind (specified elsewhere, not in this run)
Discover rails (PD94: none); release-date and length filters; generated cover placeholders; lighter
filter controls; the wordmark size; an About page (needs Marketing's copy); AI policy and report/takedown footer links
(need Legal's pages); the preview rendition, player and search (Desktop specs for PD84–PD86); BPM/key (PD87, waits on F12).

---

## P1. Track rows (PD90, DA1, DA2)

1. `TrackRow.tsx` `Cell`: for `genre` and `length`, when the value is missing render
   `<span aria-hidden="true">—</span><span className="sr-only">Genre: not set</span>` (`Length: not set`); same for
   `released` if `publishedAt` is null. Keep the column widths and `tabular-nums`.
2. Row tag (DA2): after the title link, on the same line, render the tag when `track.aiClassification` is known, text
   from `CLASSIFICATION_LABELS`. Wrap title + tag in a `flex min-w-0 items-center gap-2` line so the title keeps
   `truncate`. The tag sits above the stretched link (`relative z-10` is not needed: it isn't interactive; make sure
   clicks on it still open the track). Keep `RowProvenance` unchanged.
3. Tests:
   - Vitest (`TrackRow.test.tsx`): missing genre/length render `—` and the sr-only text; present values unchanged; the
     tag shows "Fully AI" / "AI-assisted" and is absent when `aiClassification` is null; title still the row link's
     name (the tag text is not part of it).
   - Playwright: Discover at 1280×900 still has a 57 px pitch and ≥ 11 rows (F6); at 360 the tag stays visible and the
     row doesn't grow; axe on `/discover`, a chart page and a genre page stays green.
4. Docs: `frontend.md` "Track lists": empty cells (DA1) and the row tag (DA2); ui-reference §3 and §15 status lines.

**Help (definition of done):**
- `helpContent.ts` `listener-ai-labels`: add a step or sentence: "Lists show the label next to each track's title:
  \"Fully AI\" or \"AI-assisted\"." Keep the article title (O1).
- `frontend/public/user-manual/index.html` `#listener-ai-labels`: the same sentence.
- Tours: none (the listener tour's steps don't point at rows).

**Benchmark:** Traxsource marks each row's origin (Human-Made / AI-Assisted) in the list itself; Beatport shows every
row attribute as text, never behind a click (ui-reference §3, §15). Empty values: Beatport's lists don't leave blank
cells under a header.
**Commit:** `feat(tracks): show the AI label as a tag in track rows and mark empty cells`.

## P2. Discover page (PD88, PD89, PD91, DA3, DA4)

1. Sort (DA3): from `page-lg`, unfiltered with tracks, `headerStart` becomes
   `<div className="flex items-center justify-between gap-3">{count}<div className="flex items-center gap-2"><Label …>Sort</Label><Select …/></div></div>`
   reusing the same state and options as `FilterSelect` (extract the Sort select so both places share one component;
   ids must stay unique: `discover-sort` in the header, `discover-sheet-sort` in the sheet, the tablet grid's own id).
   The page-lg filter grid drops Sort (`page-lg:grid-cols-4`); at `page-md` to `page-lg` the grid keeps Sort as today;
   filtered views keep Sort in the filter grid at every width (the header then shows "Title", F4) — record if you find
   a cleaner rule that still meets PD88 and DA3.
2. Spacing (DA4): measure hint-bottom to column-header-text at 1280 and 1920 after step 1. Below 24 px → add
   `page-lg:mt-*` to the list wrapper (visibility/breakpoint classes last).
3. Gaps (F5): where a Discover gap is off the 4/8 grid, snap it (21 → 24, 15 → 16, 9 → 8) using Tailwind steps; don't
   touch shared components for this.
4. Density: re-measure at 1280×900 with 20 mocked tracks (`discoverDensity`). ≥ 11 → keep the guard. 10 → set the guard
   to 10 with the measured top y in a comment (PD40 allows it) and record. < 10 → undo steps 2–3 one at a time until
   ≥ 10; if still < 10 with Sort in the header, put Sort back in the filter row, record the numbers and STOP this step
   only (Desktop takes it back to Phi).
5. Subtitle and meta (PD89): `DiscoverPage.tsx` lede and `ROUTE_META["/discover"].description` →
   "Browse every track on SynthCrate. Filter by genre, AI tool, vocals or AI use." Keep the UX8 comment.
6. Rename (PD91): every **filter** occurrence in F8 → "AI use": select label, chip (`AI use: …`), `aria-label`s,
   `tracks.types.ts` comment, both e2e specs (rename `discover-ai-label.spec.ts` → `discover-ai-use.spec.ts` with
   `git mv`), `DiscoverPage.test.tsx`, `SeoQueries.cs:262` → `"Unknown AI use filter."` (and its test, if one asserts the text). Count text,
   chips and the live announcement stay otherwise unchanged. The count cell's token: match the column labels'
   (`text-muted-foreground`) only if axe and the design still read clearly; record the choice.
7. Tests:
   - Vitest: Sort renders in the header from page-lg unfiltered and not in the grid; filtered keeps it in the grid;
     changing Sort in the header updates `?sort=` and resets the page; one control per id; "AI use" label and chip;
     subtitle text; meta description.
   - Integration: the 422 message for an unknown `classification`.
   - Playwright: replace the five-control row check with four filters + Sort in the header at 1100 and 1280; 800–1099
     unchanged; 360 sheet holds all five; spacing ≥ 24 px at 1280 (DA4); density per step 4; axe with a filter set.
8. Docs: `frontend.md` Discover section; `ui-reference` §11 status line ("AI use", Sort placement); Decisions Log rows
   (P4).

**Help (definition of done):**
- `helpContent.ts` `discover-browse`: summary → "Discover lists every track on SynthCrate. Filter it by genre, by the
  AI that made it, by its vocals or by AI use, and sort it by newest, oldest or title."; step → "Use Genre, Made with,
  Vocals and AI use to narrow the list. Change the order with Sort, above the list on a computer, or in \"Filters\"
  on a phone. Each filter you set shows above the list; select it to remove it, or choose \"Clear all\"."
- `helpContent.ts` `listener-ai-labels` tip (line ~382): "On Discover, filter by \"AI use\" to see only Fully AI or
  AI-assisted tracks."
- `frontend/public/user-manual/index.html`: `#discover-browse` lede and step, `#listener-ai-labels` tip: the same text.
- Tours: `tours/listenerTour.ts` step 1 body → "Browse every track here. Filter by genre, the AI that made it, vocals
  or AI use, and sort by newest, oldest or title."
- Grep Help, the manual and tours for any other "AI label" that names the filter; change it and list it.

**Benchmark:** Beatport's track lists carry their sort ("Sort By") with the list, and its column "Label / Remixers"
means the record label, which is why the filter can't be called "AI label" in a Beatport-style store.
**Commit:** `feat(public): move Discover's sort to the list header and rename the filter "AI use"`.

## P3. Public header and footer (PD92, DA5, DA6, DA7, F12)

1. Contained header (PD92): `PublicPageHeader`'s inner row gets `mx-auto w-full max-w-6xl` (keep `px-4 py-1.5`, the
   fold `ref`, and the sticky full-width `<header>` background). Check that the fold threshold (`HEADER_FOLD_BELOW_REM.public`)
   still holds at 390 px / 200 % (the existing Playwright checks).
2. Active nav (DA7) in `navClass`.
3. Avatar: replace the raw `violet-*` classes with tokens (`bg-primary/15 border-primary/40 text-primary` or the
   project's nearest; hover `bg-primary/25`). Check contrast of the initials ≥ 4.5:1 in both themes and record it.
4. Account menu: "Help" item (all roles) linking to `/user-manual/index.html` (a plain `<a>`: it's a static page);
   listener "Account" item (DA6).
5. Footer (DA5): "Help" first in `POLICY_LINKS`' nav (rename the nav's `aria-label` to "Help and policy links").
6. Select chevron (F12): `opacity-50` → `text-muted-foreground` (no opacity) in `select.tsx`. Shared component: run the
   whole Vitest suite and the axe specs.
7. Tests:
   - Vitest: header inner row has the max-width classes; `aria-current` item carries the indicator class; account menu
     shows Help for every role, "Account" instead of "Dashboard" for listeners, "Dashboard" for the others; footer
     Help link first and `href="/user-manual/index.html"`.
   - Playwright: at 1920 the wordmark's left edge and the Discover `h1`'s left edge differ by ≤ 1 px; the public header
     checks at 320/360/390(200 %)/1280 still pass; footer Help opens the manual.
8. Docs: `frontend.md` header section (contained row, nav indicator, menu items), footer section.

**Help (definition of done):**
- `helpContent.ts`: add a short "Where to find Help" line to `catalog-home` (or the article that introduces the public
  pages; record which): "Help is linked at the bottom of every page and in your account menu."
- `frontend/public/user-manual/index.html`: the same line in the matching section.
- Tours: none (the public pages have no tour; the signed-in Help button is unchanged).

**Benchmark:** check Beatport's, Bandcamp's and SoundCloud's public footers and account menus for their Help/Support
links on the live sites and record what you find (Desktop didn't verify this); the change stands either way, since
listeners have no way to reach Help today (F11).
**Commit:** `feat(public): contain the public header and add Help to the footer and account menu`.

## P4. Investigate the track with no duration (F13). Report only.

1. Read-only: find why a published track has `DurationMs` (and genre) null: the upload/inspection code path
   (`docs/specs/audio-inspection-and-worker.md`, the handler that sets duration), and a read-only `SELECT` on the local
   database for published, non-deleted tracks with null duration or genre (counts only; no names, no emails in the
   report).
2. Report: the cause, how many local rows are affected, and a proposed fix (backfill and/or a publish rule), as a
   Desktop decision. **No code change, no data change** in this run.

## P5. Records and close
- Decisions Log rows: PD84–PD95 (Phi, status page, 2026-12-06 21:13 and 21:43; PD93 "suspended: its question said staff
  picks didn't exist; replaced by PD94"; PD84–PD87 "carried out by later specs") and DA1–DA7 (Desktop spec, D48), plus any Code decision. Mark
  D37 AI4 "superseded by PD88" and PD63 "reversed by PD91" in their rows.
- Run report: phases, measurements (P2 spacing and density at each step), tests (counts), Help surfaces, O1's list of
  remaining "AI label" strings, P4's findings, open items, local verify commands. Copy this prompt to
  `docs/claude/overnight-prompt-discover-audit-fixes-2026-12-06.md`.
- Commit: `docs(claude): record PD84-PD95 and the D48 run`.
- Final self-check: clean build; all suites green; `dotnet format --verify-no-changes`; `tsc -b`; lint 0 errors; entry
  chunk under budget; no drift into §3; no PII in logs; Help updated in every phase that changed a user surface.
- `claude-shared\handoffs\code-report-discover-audit-fixes-2026-12-06.md` (README row verbatim in it), refreshed
  handoff, `log.md` lines.

## P6. GitHub (PD95)
Only if P5's self-check is fully green and no phase hit a STOP:
1. `git push -u origin feat/discover-audit-fixes-2026-12-06`; `gh pr create` with a body listing P1–P5, the Help
   surfaces, the density measurement and the PD/DA rows, ending with the attribution lines from your session.
2. Wait for the 7 required checks. Green → `gh pr merge --merge` (merge commit; auto-delete of the head branch is on,
   PD19). Red → don't merge, don't retry with changes beyond a flaky-test rerun of the failing job once; record and
   leave the PR open for Phi.
3. After the merge: post-merge CI and CodeQL on `main`; `git checkout main && git pull --ff-only`; `git branch -d` the
   local branch. Record the PR number, merge commit and check results in the run report, the code report and the
   handoff. If the run report was committed before the merge, its merge facts go in the code report only.
