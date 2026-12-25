# Overnight prompt: charts and covers on phones, search rows, a phone menu (D69, 2026-12-25)

**Requester:** Phi, chat, 2026-12-25 01:00 (N84 a, N85 a: PD196, PD197).
**Origin:** D64's five undrawn pages (`run-report-theme-public-2026-12-24.md` §0). Desktop looked at all ten screenshots and read the code at
`aa73118`; nothing was run.
**Mode:** fully autonomous, no user present. Never stop to ask. A STOP ends the run with nothing pushed.
**Order:** after D68 (`desktop-prompt-accounts-sessions-2026-12-24.md`), one run at a time. If D68 stopped without merging, this run may still
start from `aa73118`: the two share one file, `PublicPageHeader.tsx` (D68 changes only its sign-out).
**Scope:** frontend only: five components, their tests, Help, one CI comment. No C#, no migration, no package, no new colour.
**GitHub:** one branch, one PR; Code merges it itself under PD145 when §8 is clean, all 7 required checks are green on the PR head,
there is no conflict and no STOP. Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before phone-polish`, never a stash
git checkout main && git pull --ff-only && git checkout -b fix/phone-polish-2026-12-25
git config core.hooksPath .githooks
```
Leave the untracked `.claude/settings.local.json` out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git merge-base --is-ancestor aa73118 origin/main && echo ok
git log --oneline -1 origin/main      # D68's merge commit as the newest handoff names it, or aa73118 if D68 did not merge
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only, or D68's own PR if it stopped
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline:** the counts in D68's run report; on `aa73118`: Vitest 2121, Playwright 255, built site 45, `test:csp` 18, lint 0 / 7, entry 304.3 KB.
Run the browser suite one test at a time.

## 1. Decisions

**Phi's, record in the Decisions Log:**
- **PD196** (N84) The release, creator, genre, chart and search pages keep the look D64 gave them. Four details are fixed: covers under the play
  button and chart titles on phones; the five lines and the covers on the search page.
- **PD197** (N85) Every phone gets a Menu in the public header, with the three charts, Sign in and For creators. Discover, search and Sign up
  stay in view.

**Desktop's, record them too:**

| ID | Decision |
|---|---|
| PP1 | The play control over a cover is a 28 px dark disc behind the icon, at every width. Its target stays 44 px |
| PP2 | On charts below `page-md`, the movement goes under the rank |
| PP3 | The search page's "All" tab lists tracks as its "Tracks" tab does (`table`). Everywhere, the strip under a creator is at most 20rem wide |
| PP4 | "Phone" means below `sm` (640 px), where Charts is hidden today. Signed in there is no Menu: the Charts button itself shows on phones when it fits |

Code's own start at the next free number after D68's (PD198 if D68 didn't run). **Keep:** D48-C2 (the tag never squeezes the title), D58
(the lines), D26 DP15 (folding), PD160 (the Charts menu), PD163 (no motion on phones), PD180.

## 2. Phases

### A. Rows on phones (PD196, PP1, PP2)

**Covers.** `PlayButton.tsx`, variant `overlay`, is `bg-background/80` over the whole 40 px cover, always visible on touch: covers look black. Make
the button itself transparent and put the icon in a centred 28 px disc (`rounded-full bg-background/80`, icon 16 px). Hover makes the disc solid. The
focus ring stays on the 44 px button. Loading and pause use the same disc.

**Titles.** `ChartPage.tsx` puts a 2rem rank and a 2.5rem movement side by side, so the text column is about 90 px at 390 and "Midnight Ferry" is cut.
Put both in one box: a column 2.5rem wide below `page-md` (rank above, movement below, both centred), side by side as today from `page-md`. Screen
readers still hear the rank, then the movement. Staff picks have no movement: only the rank, 2rem.

**Enlarged text (open since D64).** At 200% text on a 390 px phone, chart rows are 154 px and release rows 42 px wider than the screen. Give `table` rows the
rule plates have (PD180): in a list under 12rem wide, the cover goes, and play, provenance and actions take a second line. The play control is
then a visible button (`standalone`), not an overlay.

**Tests.** Playwright, touch and mouse: at 390 and 360 a cover's corner pixel keeps its colour with the play control shown; the target is 44 px and the icon
has at least 3:1 against its disc over a white and a black cover; on `/charts/top-100` the text column is at least 130 px at 390 and 100 px at 360, and
"Midnight Ferry" is whole at 390; at 200% text and 390 px there is no sideways scroll on a chart, a release, a creator, a genre and the search page.
**The cover and title tests must fail on today's code.** Update `track-row-tag.spec.ts:112` and `:258` for the new widths; the tag rule itself
doesn't change. Vitest: rank and movement order; Staff picks.
**Benchmark:** WCAG 2.2, 1.4.10 (reflow), 1.4.11 (3:1 for controls), 2.5.8 (target size). Search for how Beatport's or SoundCloud's phone lists show a play control on a
cover and cite it, or say they couldn't be seen (both refused automated visits on 2026-12-24).
**Help:** no Help change: `listener-charts` step 3 and the tour's "Play a preview" stay true. Check both.
**Commit:** `fix(tracks): covers and chart titles stay readable on phones`.

### B. The search page (PD196, PP3)

- `SearchPage.tsx`: the "All" view's `TrackList` becomes `variant="table"`, like the "Tracks" tab. If nothing else uses `compact` then, leave the variant in
  place and say so; don't remove it here.
- `TrackRow.tsx`: the strip under the creator gets `max-w-80`. Phones don't change (their column is narrower); widths from 420 px to 1099 px do.
- `ReleaseGrid`: `CoverArt size="md" className="w-full"` is 96 px high and as wide as its column, so covers are cropped. Use the square size (`lg`), filling the
  column. No layout shift while images load.

**Tests.** Playwright: at 1280 the strip is 96 px wide on both tabs, at 900 at most 320 px; release covers are square at 390, 800 and 1280; the first
screen of "All" passes axe. Vitest: the grid. **Both must fail on today's code.**
**Benchmark:** release covers are square everywhere else on the site (D18, CV6).
**Help:** no Help change; check `catalog-search` and the article on the five lines for words about where the lines are.
**Commit:** `fix(search): the same rows on both tabs, and square covers`.

### C. A Menu on every phone (PD197, PP4)

In `PublicPageHeader.tsx`, signed out:

| Header | Shows |
|---|---|
| From `sm`, fits | As today |
| Below `sm`, fits | Mark, search, Discover, **Sign up**, **Menu** (Top 100, Hype, Staff picks, Sign in, For creators) |
| Folded (`useHeaderFold`, enlarged text) | As today: Mark, search, Discover, Menu, with Sign up **inside** it |

- One `SiteMenu`, told whether it holds Sign up. An entry is never both in the row and in the menu for the same visitor. Use classes for the `sm`
  switch, so nothing jumps on load, and the measured value for folding, as today.
- The Menu button is marked as the current section on `/charts/*`, like the Charts button. Below 400 px it is the icon alone, named "Site menu".
- With two links fewer, "Sign up" and "Discover" stay on one line at 320 px (this closes N28).
- Signed in, below `sm`: show the Charts button when the row isn't narrow. When it is, hide it as today.
- Measure `HEADER_FOLD_BELOW_REM.public` again: the row is shorter now, so 20 may be too high. Change it only with a measurement in the report.
- The four in-app layouts and the footer don't change.

**Tests.** Playwright at 320, 360, 390, 639 and 640, signed out and as a listener: what shows, 44 px targets, one line per link, no sideways scroll; the menu from the keyboard,
inside the window, Escape returns the focus, axe; Menu then Top 100 opens the chart. Update `public-page-breakpoints.spec.ts:286` and `:310`. Vitest: the three
states. **"Charts can be reached from the header at 390 px" must fail on today's code.**
**Benchmark:** search for the phone headers of SoundCloud, Bandcamp and Beatport; cite what can be seen. **Missing** today (no charts in the phone header).
**Help (definition of done):** `helpContent.ts` `listener-charts` step 1 ("… or in the site header. On a phone, the three are under \"Menu\", or under
\"Charts\" when you're signed in.") and `sign-up-creator` step 1 ("under \"Menu\" on a phone"); `user-manual/index.html`, the same two sentences
(`:618`, `:657`). Tours: `listenerTour.ts` "Charts" points at the listener's own menu, not this header: no change.
**Commit:** `feat(public): a menu with the charts on every phone`.

### D. One comment

`.github/workflows/ci.yml:198` says the built-site step runs "four of its files"; it runs five. Fix the word, nothing else in `.github/`.
**Commit:** `chore(ci): the built-site comment names five files`.

## 3. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled. `k8s/`. Any other line in `.github/`.
- Plate rows and the home page, the dome and round play keys, colours, fonts, motion. Sign-in, account, creator and admin pages (D65, D66).
- What the five lines mean and how they are drawn. Player logic. Dormant modules stay off. Dependabot PRs.

## 4. Do not build blind

A bottom navigation bar on phones; swipe on rows; a genre menu in the header; removing the `compact` variant.

## 5. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`). TypeScript strict, no `any`.
- No C# in this run; if any seems needed, STOP. (Standing rules, not triggered: explicit types; MediatR and FluentValidation, a validator per
  endpoint; `.RequireAuthorization("<Policy>")` or an AllowAnonymous row; `OwnershipGuard` and a 404 integration test on owned writes and
  non-public reads.)
- No PII, IPs or addresses in logs; no secrets; no `console.log`. Palette tokens only (the raw-palette check). `PublicPageHeader` is in the
  entry chunk: at most 0.5 KB over the baseline.

## 6. After each phase

```bash
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm exec playwright test e2e/track-row-tag.spec.ts e2e/public-page-breakpoints.spec.ts e2e/public-header-footer.spec.ts e2e/preview-player.spec.ts e2e/catalog-search.spec.ts
```
Never start a phase on a red build. PD65: one rerun for a known flake, then STOP.

## 7. Docs in the same change

`architecture.md` (Decisions Log: PD196, PD197, PP1 to PP4, Code's own); `frontend.md` (the row on narrow lists, the header's three states).

## 8. Final self-check

1. Clean build; full Vitest, Playwright, built site and `test:csp`; lint 0 errors; entry within §5; `dotnet format SynthCrate.slnx --verify-no-changes` clean with no C# diff.
2. The tests marked "must fail on today's code" did; the report shows it.
3. `git diff --stat main`: only `frontend/`, `docs/claude/` and one line of `ci.yml`. Nothing from §3.
4. No `console.log`, nothing personal logged. Help changed for C in both files; "no Help change" stated for A, B and D with the reason; `helpScope.test.ts` green.

## 9. Deliverables

- Commits as named, plus `docs(claude): D69 decisions, notes and run report`.
- `docs/claude/overnight-prompt-phone-polish-2026-12-25.md` (this file, moved by Code) and
  `docs/claude/run-report-phone-polish-2026-12-25.md`: built, deviations, open decisions, test counts, Help surfaces, known gaps, local verify commands, and
  before and after screenshots at 390 px of a chart, a genre page, the search page and the open Menu, and of the search page at 1280 px.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
