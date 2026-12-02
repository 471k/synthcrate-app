# Overnight prompt: Discover row density and a fold for the public header (D26, 2026-12-02)

**Requester:** Phi · **Origin:** decision form sheet `2026-12-02c`, submission `72030liaoq1mso91cvr6`, 17:28: PD40
(compact Discover's chrome, keep the hint) and PD41 (fold the public header when its links don't fit). Both close the
two `test.fixme` checks D24 left open. Facts read by Desktop from `feat/discover-polish` at `f5713fc`, 2026-12-02 17:30.
· **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that phase and anything that depends on
it: record why and continue.
**Run order:** after D25 in the same session. Branch from `main` once D25 has merged `feat/discover-polish`; if D25 P3
didn't merge, branch from `feat/discover-polish` instead and record it.
**GitHub:** **no push, no PR, no merge.** Phi's go-ahead (PD39) covered only the two D24 branches. Commit locally and
record "waiting for Phi's go-ahead". Never write a closing keyword followed by `#<number>`.

---

## 0. Before anything

### 0.1 Live-state check (STOP and report if it differs)
```bash
git status --short                                   # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # equal: D25's last merge (feat/discover-polish)
git log --oneline -1 origin/main                     # "Merge pull request #… from 471k/feat/discover-polish"
```
(If D25 P3 didn't merge: `main` = D25's P2 merge or `33fbd2b`; branch from `feat/discover-polish`.)

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b fix/discover-density-header-fold`.
First commit: D25's records (`docs/claude/run-report-merge-d24-2026-12-02.md`,
`docs/claude/overnight-prompt-merge-d24-2026-12-02.md`) as `docs(claude): record the D24 merges`.

### 0.3 Baseline
Full suite (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright both projects, `PLAYWRIGHT_PORT=5098`).
Red → record and STOP. Run report: `docs/claude/run-report-discover-density-header-fold-2026-12-02.md`.

---

## 1. Facts (from `f5713fc`; re-read on the branch, live code wins)

| # | Fact | Where |
|---|---|---|
| F1 | At 1280×900 the Discover list starts at y = 338: 57 px site header, the layout's 40 px top padding (`py-10`), title + lede (`header.space-y-2`), the filter row (`mt-4`, labelled selects with the "Made with" hint), the result line (`mt-6`, count + chips, `min-h-11` only with chips), the list wrapper (`mt-2`), the column header (`pb-2`, `border-b`). Row pitch 57 px (56 + hairline). 9 rows fit; 11 need y ≤ 274 (64 px less). | Code's D24 report; `DiscoverPage.tsx:186-262`; `PublicCatalogLayout.tsx:10-13` |
| F2 | `TrackList` renders an `aria-hidden` header row (`hidden … page-lg:flex`, `px-3 pb-2 text-xs font-medium`): "Title", then the column labels, then a `w-11` spacer. It has no slot for other content. | `features/tracks/components/catalog/TrackList.tsx` |
| F3 | `e2e/public-page-breakpoints.spec.ts:127-140`: a passing "≥ 9 rows, pitch 57" check and `test.fixme("Discover: at 1280x900 at least 11 of 20 rows sit above the fold …")`. `:167-175`: public-header checks at 320/360/1280 px (100 %) and 390 px at 200 % text, the last one `test.fixme`. | as listed |
| F4 | `PublicPageHeader`: `BrandMark`, then `<nav aria-label="Site navigation">` with `NavLink` Discover, `ChartsNavLink` (`hidden sm:inline-flex`), then signed in `AuthenticatedNav` (avatar menu) or signed out Sign in, Sign up, For creators. Links use `HEADER_LINK` (`min-h-11 … text-xs min-[400px]:text-sm`). At 390 px / 200 % text, signed out, it overflows 171 px (169 px before D24). | `features/public/components/PublicPageHeader.tsx` (branch version) |
| F5 | The signed-in layouts already fold: `useHeaderFold<T>(belowRem)` returns `{ ref, folded }`, measured in rem (so 200 % text folds), with an overflow check that remembers the width the inline layout needed (no flip-flop); jsdom reads as not folded. Thresholds in `HEADER_FOLD_BELOW_REM` (`owner 24, artist 24, client 22, admin 22.5`). `HeaderActions` folds Help and feedback into a "More" `DropdownMenu` (ghost icon button, `aria-label`, `data-tour`), never the bell or the account menu, and only when folding saves a control. | `shared/hooks/useHeaderFold.ts`; `shared/components/HeaderActions.tsx`; `layouts/AdminLayout.tsx:88` |
| F6 | Help that names the public header: `listener-charts` step 1 "Open \"Charts\" in the menu, or in the site header on wider screens, to see this week's Top 100." | `features/help/helpContent.ts:514`; manual `#listener-charts` |
| F7 | `mobile-header.spec.ts` covers only the signed-in app header; public header reflow lives in `public-page-breakpoints.spec.ts` (Code's D24 gotcha). `cn()` drops an earlier `hidden` when a later class sets `inline-flex`: put visibility classes last. Docs in the working tree are CRLF. | Code's D24 report |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD40 | Compact Discover's chrome, keep the hint: count onto the column-header line, tighter top padding; the test asserts what fits (11, or at least 10, recorded) | Phi (form, 2026-12-02 17:28) | P1 |
| PD41 | Fold the public header when its links don't fit: Charts, Sign in, Sign up, For creators into one "Menu"; brand and Discover stay visible (and the account menu, signed in); Playwright check at 390 px / 200 % text | Phi (form, 2026-12-02 17:28) | P2 |
| DP13 | **Where the count goes:** from `page-lg`, on an unfiltered list (no chips), the count replaces "Title" as the first cell of the column-header row ("24 tracks"); the standalone result line is then `page-lg:hidden`. With chips, or below `page-lg`, the result line stays as it is and the header keeps "Title". The header row stops being `aria-hidden` as a whole: the count cell is visible to screen readers, the column labels stay `aria-hidden`. `LiveAnnouncement` keeps announcing changes. | Desktop spec (D26) | P1 |
| DP14 | **Padding lever:** `PublicCatalogLayout` gains `density?: "default" \| "compact"`; `compact` uses `pt-6 pb-10` instead of `py-10`. Only Discover passes it. Other levers, in this order, only as needed: `header.space-y-2` → `space-y-1`; filter row `mt-4` → `mt-3`; list wrapper `mt-2` → `mt-1`. Never remove the hint, the column header, a label, or shrink a 44 px target or the row. | Desktop spec (D26) | P1 |
| DP15 | **Public header fold:** reuse `useHeaderFold` on the public header with its own threshold `HEADER_FOLD_BELOW_REM.public` (measure the signed-out inline width at 390 px, 100 % text, like the 23 Nov values; round up to 0.5 rem). Folded: brand, Discover, then one "Menu" button holding Charts, Sign in, Sign up, For creators. Folding only happens when it saves at least two controls (the `HeaderActions` rule), so **signed in the header never folds**: only Charts could move, and the avatar menu always stays (as the account menu does in `HeaderActions`). | Desktop spec (D26) | P2 |

**Open (flag, never guess):** whether Charts should also move into the menu below `sm` at normal text (today it's
hidden there, risk-areas P8). Not changed here: the fold only triggers on overflow / the rem threshold.

## 3. Do not touch
The "Made with" hint, the column header's column labels, row height and the 56 px pitch, 44 px targets; Discover copy
(UX8); `HeaderActions` and the signed-in layouts' fold behaviour (reuse the hook, don't change it); the wordmark; nginx,
CSP; `main` directly, pushes, PRs; `chore/extraction`, `c2508a9`; CD; dormant modules; the run skill's MySQL default.

## 4. Constraints (restated)
No new npm or NuGet packages. RTK Query; no `useEffect` for data (the fold uses the existing `useHeaderFold` layout
effect, an approved measurement use). TypeScript strict, no `any`. No backend change in this run. Never log PII; no
secrets; no `console.log`. Tests ship with every change; build and test after each phase. `frontend.md` wins on visuals;
44/46 px are project targets, never called WCAG. Visibility classes last in `cn()` (F7).

---

## P1. Discover density (PD40, DP13, DP14)

1. `TrackList`: new optional prop `headerStart?: ReactNode`. When given, it renders in place of the "Title" label as
   the header row's first cell (`flex-1`). The header `div` loses `aria-hidden`; the "Title" span (when shown), each
   column label and the spacer get `aria-hidden="true"`. Keep `data-testid="track-list-header"` and the classes.
2. `DiscoverPage`: unfiltered and `data` present → pass
   `headerStart={<p className="text-xs font-medium text-foreground">{countText}</p>}` and give the standalone result
   line `page-lg:hidden` (visibility class last). Filtered (chips present) → no `headerStart`; the result line stays at
   every width.
3. `PublicCatalogLayout` `density` prop (DP14); Discover passes `density="compact"`.
4. Measure at 1280×900 with 20 mocked tracks (the existing `discoverDensity` helper). Apply the DP14 levers in order
   until 11 rows fit or the levers run out. Record the list's top y and rows above the fold after each step.
5. Tests:
   - Playwright: replace the `test.fixme` with a real check at the reached value: `≥ 11` if reached, otherwise
     `≥ 10` with the measured top y in a comment (if fewer than 10, keep `fixme` and record: Desktop will put it back
     to Phi). The pitch check (57) stays. Also check that at 1280 the count is visible inside the header row and the
     standalone line is hidden; with a filter set, the line with chips shows and the header says "Title".
   - Vitest: `TrackList` renders `headerStart` instead of "Title"; the column labels are `aria-hidden` and the
     `headerStart` content isn't; `DiscoverPage` passes the count only when unfiltered; layout `compact` classes.
   - axe on `/discover` (existing accessibility spec) stays green.
6. Docs: `frontend.md` "Track lists": the `headerStart` slot and when Discover uses it; "Public catalog layout": the
   `density` prop.
**Help:** no Help change (nothing to do differently; the count moves on wide screens only).
**Benchmark:** Beatport and Traxsource reach 11–12 rows per 900 px screen with the filters above the list
(ui-reference §3); Beatport shows the result count beside its table controls, not on a line of its own.
**Commit:** `fix(public): fit more Discover rows on a desktop screen`.

## P2. Public header fold (PD41, DP15)

1. `HEADER_FOLD_BELOW_REM.public`: measure the signed-out header's inline width at 390 px, 100 % text (Playwright,
   `scrollWidth` of the header's inner row), convert to rem, round up to 0.5. Comment the measurement and date like the
   existing values.
2. `PublicPageHeader`: `const { ref, folded } = useHeaderFold<HTMLDivElement>(HEADER_FOLD_BELOW_REM.public)` on the
   inner flex row. Fold only when `folded` and signed out (signed in, only Charts could fold, DP15).
   - Folded: brand, Discover `NavLink`, then a `DropdownMenu` trigger: `Button variant="ghost"`, `min-h-11 min-w-11`,
     `Menu` icon + visible text "Menu" from `min-[400px]` (icon only below), `aria-label="Site menu"`, focus ring as the
     other header links. Items (`DropdownMenuItem asChild` with `Link`): Charts (`aria-current="page"` on `/charts/*`),
     Sign in, Sign up, For creators.
   - Not folded, and always signed in: exactly today's header.
3. Tests:
   - Playwright (`public-page-breakpoints.spec.ts`): the 390 px / 200 % check becomes a real test (no sideways scroll,
     nothing past the edge, the trigger and every visible link ≥ 44 px); open the menu at 390/200 %, check its four items
     and that Sign up navigates. 320/360/1280 at 100 % stay unfolded and green. Add signed in at 390/200 %: no
     overflow, avatar menu visible. If signed in overflows, keep that one check as `fixme`, record the width and
     STOP only that check (Desktop puts it to Phi).
   - Vitest (`PublicPageHeader` tests, mocking `useHeaderFold` to `folded: true/false`): folded and signed out renders
     the trigger and moves the four links; unfolded is unchanged; folded and signed in shows no menu and keeps the
     avatar; `aria-current` on Charts inside the menu on `/charts/hype`.
4. Docs: `frontend.md` "Theme scope and brand mark" or the header section: the public header folds with
   `useHeaderFold` (threshold, what folds, what never folds).
**Help (definition of done):**
- `helpContent.ts` `listener-charts` step 1 → "Open \"Charts\" in the menu, or in the site header on wider screens (on
  a phone with large text, under \"Menu\"), to see this week's Top 100."
- `frontend/public/user-manual/index.html` `#listener-charts`: the same sentence.
- Grep Help and the manual for any other step that sends people to the public header's Sign in, Sign up or For
  creators links; add "(under \"Menu\" on a phone with large text)" where one exists, and list what you changed.
- Tours: none (the public pages have no tour).
**Benchmark:** catalog stores collapse secondary header links into one menu on narrow screens; SynthCrate's own
signed-in header already folds by rem so 200 % text folds too (S05, WCAG 1.4.4/1.4.10 intent).
**Commit:** `fix(public): fold the public header's links into a menu when they don't fit`.

## P3. Records and close
- Decisions Log: PD39–PD42 (Phi, form, 2026-12-02 17:28) and DP13–DP15 (Desktop spec, D26), plus any Code decision.
- Run report: both phases, the measurements (P1 each lever, P2 threshold), tests (counts), Help surfaces, open items.
  Copy this prompt to `docs/claude/overnight-prompt-discover-density-header-fold-2026-12-02.md`.
- Commit: `docs(claude): record PD39-PD42 and the D26 run`.
- Self-check: clean build, all suites green, format, `tsc -b`, lint; no drift into §3; Help updated.
- `claude-shared\handoffs\code-report-discover-density-header-fold-2026-12-02.md` covering **D25 and D26** (README row
  verbatim in it), refreshed `handoff-2026-11-30.md`, `log.md` lines. State "waiting for Phi's go-ahead" for this
  branch.
