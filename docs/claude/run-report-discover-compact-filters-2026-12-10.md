# Run report: the compact Discover filter bar and one brand mark (D54 Part B)

Prompt: `docs/claude/overnight-prompt-land-search-compact-filters-2026-12-10.md` (Desktop's D54, rev. 3), Part B. Run by
Claude Code on 2026-12-14; the file keeps the prompt's date. Branch `feat/discover-compact-filters-2026-12-10`, from
`30079d1` (Part A's merge, #77). Decisions: PD122 carried out, N27, D54-C1, D54-C2. No STOP; PD65's rerun was used once
(§4).

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-10.md`.

## 1. What was built

| # | Change | Commit |
|---|---|---|
| B1 | `FilterSelect` has a `compact` form, used by Discover's filter grid (from page-md): the facet's name inside the trigger as an `aria-hidden` muted prefix ("Genre  All", "Released  Any time"), the real label `sr-only`, the value truncated, 44 px high, the `border-input` boundary unchanged. Hints and errors stay below. The phone sheet, the filters, their order, the URL state, the chips and Sort's control are unchanged | `e018c8c` |
| B2 | `PublicPageHeader`: the wordmark hides with `max-[400px]` instead of `max-[399px]`, so one mark shows at every width | `6f0870f` |
| Records | Decisions Log (PD122 carried out, N27, D54-C1, D54-C2), this report. `frontend.md` (the compact bar, the new density numbers) went with B1 | this commit |

**Code decisions**
- **D54-C1.** From 800 to 1099 px Sort is in the filter grid with its visible label above. With the filters' labels
  gone, its trigger would sit 24 px lower than AI use and Released beside it. Its grid cell now takes `-mt-6`, which
  lifts the label into the gap under Vocals. Sort's own control is untouched (PD97).
- **D54-C2.** `scripts/measure-rendered-contrast.ts` didn't run: it imported test helpers the extraction had removed.
  It now signs in as the admin, has a `border` mode and covers Discover's filters. 10 of its 38 older rows say "Not
  found" (template elements that no longer exist); they were left as they are.

## 2. Measurements (B1)

Playwright, mocked API, 20 tracks, both themes (identical):

| Viewport | List top before | List top now | Rows above the fold |
|---|---|---|---|
| 1280 × 900, unfiltered | 306 | 282 | 10 (unchanged; an eleventh needs 273) |
| 1280 × 900, filtered | 374 | 350 | 9 (unchanged; a tenth needs 330) |

The density guards' maximums are now 282 and 350. At 800, 1099, 1100, 1280 and 1920 px, filtered or not, there is no
sideways scroll and every trigger is 44 px high.

Contrast, from `scripts/measure-rendered-contrast.ts`:

| What | Light | Dark | Needed |
|---|---|---|---|
| Trigger border against the page | 3.99:1 | 4.46:1 | 3:1 (WCAG 1.4.11) |
| Trigger border, filter set | 3.99:1 | 4.46:1 | 3:1 |
| Facet name inside the trigger | 5.76:1 | 8.82:1 | 4.5:1 |
| Value | 15.87:1 | 15.87:1 | 4.5:1 |

**Benchmark: not verified.** The prompt asks how two peer browse pages name their facets. `bandcamp.com/discover` answers
automated fetches with a challenge page, and `beatport.com`, its help centre and Traxsource answer 403; those refusals
were not worked around. The secondary pages that did load (Bandcamp's launch post of 2023-12-12, DJ TechTools, Hypebot,
Digital DJ Tips, On The Rise DJ Academy) list facets but never say whether the name sits inside the control. Nothing is
claimed from memory. Someone can settle it by opening both pages in a browser; PD122 does not depend on it.

## 3. Found, not changed: coloured borders don't show anywhere in the app

`src/index.css:387` has an unlayered `* { border-color: var(--color-border); }`. In Tailwind v4 the utilities are in a
cascade layer, and unlayered CSS beats layered CSS, so **no `border-<colour>` class has any effect**. Measured on
Discover with a filter set: the trigger has the class `border-primary` and a computed border of `rgb(128, 113, 141)`, the
plain control colour. It was the same before this change, and the rule dates from the extraction.

- About 53 uses in `src` are affected: `border-destructive` (29), `border-primary` (14), `border-transparent` (6),
  `border-rule` (4). For example, invalid fields get no red border, and an active Discover filter no violet one.
- On Discover the active state still shows through the medium weight, the value itself and the chips.
- The likely fix is moving the rule into `@layer base`. It would change how borders look across the whole app, so it
  needs Phi's decision and its own visual check. This run did not touch it.

## 4. Suite on the branch (`6f0870f`)

| Suite | Part A (`main`, `30079d1`) | Now |
|---|---|---|
| Unit | 2414 | 2414 |
| Integration | 672 | 672 |
| Vitest | 1905 | 1908 (+3) |
| Playwright | 328 | 338 (+10: five tests, both themes) |
| `test:csp` | 16 | 16 |
| Lint | 0 / 7, raw-palette ok | 0 / 7, raw-palette ok |
| Entry chunk | 299.7 KB | 299.7 KB of 325 KB |

Build 0 warnings, `dotnet format --verify-no-changes` and `tsc -b` clean.

**PD65, used once.** The first full Vitest run had 1 failure in 1908, outside this part: `TrackGenre.test.tsx:233`
("says loading, then offers a retry…"). `findByText("Loading genres…")` found the text, and it was replaced before the
assertion on the next step read it. The one full Vitest rerun was entirely green (1908). The test is a race and can fail
again; holding the mocked answer back until the loading text has been asserted would fix it.

## 5. Tests added

- Vitest `DiscoverPage.test.tsx`: the five grid filters by accessible name, their `aria-hidden` prefix, the `sr-only`
  label, the boundary and active classes, Sort's visible label; the sheet's visible labels. `PublicPageHeader.test.tsx`:
  both marks switch at 400.
- Playwright `discover-ai-use.spec.ts`: one line and 44 px at 800, 1100 and 1280 with a long genre name truncated; Sort's
  alignment at 800; axe unfiltered at 768, 800 and 1280; the sheet's labels at 390. `public-page-breakpoints.spec.ts`:
  the new list tops; one brand mark at 398, 399, 400 and 401.
- The prompt names 768 px as a grid width. The grid starts at page-md (800), so 768 checks the page with the sheet's
  button and 800 checks the grid.

## 6. Help surfaces

No Help change: the filters' names, order and behaviour are unchanged. `discover-browse` in `helpContent.ts` and the
manual were re-read; neither says where the labels sit, and no tour step points at a filter label. B2 has no behaviour
change.

## 7. Verify locally

```bash
cd frontend
node node_modules/vitest/vitest.mjs run src/features/public
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/discover-ai-use.spec.ts e2e/public-page-breakpoints.spec.ts
node node_modules/vite/bin/vite.js --port 5099 --strictPort      # in another terminal, then:
PLAYWRIGHT_BASE_URL=http://localhost:5099 node scripts/measure-rendered-contrast.ts
```
