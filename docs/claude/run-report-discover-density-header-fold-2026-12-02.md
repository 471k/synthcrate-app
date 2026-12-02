# Run report: Discover density and the public header fold (D26, 2026-12-02)

Prompt: `docs/claude/overnight-prompt-discover-density-header-fold-2026-12-02.md` (Desktop's D26; PD40, PD41, DP13–DP15).
Run by Claude Code on 2026-12-02 from about 17:55 (Europe/Paris), after D25 in the same session. **Local branch only:
`fix/discover-density-header-fold`, not pushed, no PR.** Waiting for Phi's go-ahead.

## 0.1 Live state and base

- D25 P3 had not merged when D26 started (GitHub Actions outage; see `run-report-merge-d24-2026-12-02.md`).
- So, as the prompt allows, the branch was cut from `feat/discover-polish` (`f5713fc`).
- Its first commit, `3666279`, holds D25's records (that report so far, plus the D25 prompt copy).
- Once #42 merged, `main` was merged into the branch (`8e48c5c`). After #43, `main` was merged again (`0a56015`). That second merge changed no content: its only conflict was the same spec file, and the branch's side was kept.
- **One conflict:** `frontend/e2e/public-page-breakpoints.spec.ts`, where both sides appended tests. Both were kept: D26's header tests, then the service-worker test.
- No baseline was re-run before P1: the code equalled `f5713fc`, whose D24 closing suite was green.

## P1. Discover density (PD40, DP13, DP14): 11 rows, done

**`TrackList`** has a new `headerStart?: ReactNode` prop, which replaces "Title" as the header row's first cell.
- The header row is no longer `aria-hidden` as a whole: the "Title" span, each column label and the spacer are, so the count is read out.

**Discover**, unfiltered with results:
- It passes `<p className="text-xs font-medium text-foreground">{countText}</p>`.
- The standalone result line gets `page-lg:hidden`, placed last as a visibility class. It is hidden only when the list renders, so "No tracks" states keep their line.
- With filters, the line with the chips stays at every width and the header says "Title".
- `LiveAnnouncement` is untouched.

**`PublicCatalogLayout`** has a new `density?: "default" | "compact"` prop. Compact uses `pt-6 pb-10` instead of `py-10`, and only Discover passes it.

**Measured at 1280×900 with 20 mocked tracks.** Each lever was applied in the DP14 order, and the run stopped once 11 rows fit:

| Step | List top (y) | Whole rows above the fold |
|---|---|---|
| D24 baseline | 338 | 9 |
| Count moved into the header row (DP13) | 294 | 10 |
| + `density="compact"`: `pt-6` (DP14) | 278 | 10 |
| + title block `space-y-2` → `space-y-1` | 274 | 10 (the 11th row was 1 px short) |
| + filter row `mt-4` → `mt-3` | **270** | **11** |
| List wrapper `mt-2` → `mt-1` | not applied | not needed |

These are untouched:
- the "Made with" hint;
- the column labels;
- the 56 px rows (pitch 57 with the hairline);
- the 44 px targets (a project target);
- Discover's copy.

**Tests:**
- **Playwright:** D24's `fixme` is now a real check, "at least 11 of 20 rows above the fold", which keeps the pitch at 57.
  - New check: at 1280, unfiltered, the count is in the header row with no "Title", and the only visible "20 tracks" is the header's.
  - With a genre filter, the chip, the "20 tracks match" line and "Title" show.
- **Vitest:** `TrackList` without `headerStart` (labels all `aria-hidden`) and with it (the count is readable, the labels stay hidden).
  - Layout density classes.
  - Discover's count placement: unfiltered and filtered.
  - The existing count test now expects two copies of the count, the header's and the line's, since jsdom has no media queries.
- **axe:** Discover is unchanged and green (`accessibility.spec.ts`).

**Help:** none. The count only moves on wide screens; nothing to do differently.

Commit `fc1ab62`.

## P2. Public header fold (PD41, DP15): done

**Measurement:** signed out, at 390 px and 100 % text, the inline row needs **350 px**: 11 px for the brand, 307 px for the nav and 32 px of padding.
- Links at full padding: Discover 73, Sign in 60, Sign up 65 and For creators 97 px. Charts is hidden below `sm`.
- At 320 px the same links fit in 320 px: flexbox trims their padding to 53, 57 and 83 px, they stay 44 px tall, and nothing goes past the edge.

**Code decision: the threshold is 20rem, not 22rem** (confirmed by Phi (PD44), 2026-12-02 20:47).
- The prompt's rule (round 350 px up to 0.5 rem) gives 22rem.
- But at 22rem a 320 px phone (20rem) folds at 100 % text, against the prompt's own test that 320, 360 and 1280 px stay inline.
- `HEADER_FOLD_BELOW_REM.public = 20` keeps that test true, and the hook's overflow check still folds anything that really overflows.
- A 390 px phone at 200 % text is a 12.2rem header, so it folds.
- If Desktop prefers folding at 320 px too, it's a one-value change plus the 320 px test.

**`PublicPageHeader`** calls `useHeaderFold<HTMLDivElement>(HEADER_FOLD_BELOW_REM.public)` on the inner row. It folds only when narrow **and signed out**. Folded:
- the brand and Discover stay;
- one `DropdownMenu` follows. Its trigger:
  - is a ghost `Button`, `min-h-11 min-w-11`;
  - shows the `Menu` icon, with the word "Menu" from 400 px;
  - has `aria-label="Site menu"` and the button's focus ring.
- Its items are `DropdownMenuItem asChild` with `Link`, each `min-h-11`:
  - Charts, with `aria-current="page"` on `/charts/*`;
  - Sign in;
  - Sign up;
  - For creators.

Unfolded, and always when signed in, the header is exactly as before. `useHeaderFold` and `HeaderActions` are unchanged.

**Tests:**
- **Playwright:** the 390 px / 200 % check is now a real test: folded, the trigger and every visible control at least 44 px, nothing past the edge, no sideways scroll.
  - 320, 360 and 1280 px at 100 % text stay inline (asserted).
  - The menu at 390 / 200 % holds its four items, each at least 44 px, and Sign up goes to `/register`.
  - **Signed in at 390 / 200 % passes:** no fold, the account menu shows, nothing past the edge, no overflow. So there was no `fixme` and no stop.
- **Vitest** (`useHeaderFold` mocked):
  - unfolded keeps all five links;
  - folded and signed out moves four of them into the menu;
  - Charts is current inside the menu on `/charts/hype`;
  - folded and signed in has no menu and keeps the account menu.

**Help** (`helpContent.ts` and `frontend/public/user-manual/index.html`):
- `listener-charts` step 1 now uses the prompt's sentence ("… (on a phone with large text, under \"Menu\") …").
- `sign-up-creator` step 1: the grep found "(Discover links to it too)", which is the header's For creators link. It now reads: "On the sign-in page, choose \"Create a creator account\". Discover links to it too: \"For creators\" in the site header (under \"Menu\" on a phone with large text)."
- No other step points at the header's Sign in or Sign up. `sign-up-listener` goes through the sign-in page.
- No tour change: the public pages have no tour.

**Docs:** `frontend.md`, "Theme scope and brand mark", now says that the public header folds, at what threshold, what folds and what never folds.

Commit `2d38329`.

## P3. Records

The Decisions Log has new rows for:
- PD39–PD42 (Phi, decision form, 2026-12-02 17:28);
- DP13–DP15 (Desktop spec, D26);
- two Claude Code decisions: the 20rem threshold, and the 44 px menu items with the `sign-up-creator` Help wording.

## Tests (self-check on the merged branch, `8e48c5c`)

| Check | Result |
|---|---|
| Build (Release) | 0 warnings, 0 errors |
| Unit | 1992 passed |
| Integration | 440 passed |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors (7 existing warnings) |
| Vitest | **1574 passed** (152 files), against 1566 on the D25 tree |
| Playwright (both projects) | **220 passed, 0 skipped**, against 212 + 4 skipped. Both D24 `fixme` checks are now real tests |

No drift into the prompt's "don't touch" list:
- the run skill's MySQL default;
- the PD38 specs;
- the hint, the labels, the row height, the 44 px targets and Discover's copy;
- `HeaderActions` and `useHeaderFold`'s behaviour;
- the wordmark, nginx/CSP, CD and the dormant modules.

No new packages.

## Open items

- **The threshold (20rem against the rule's 22rem)**, above: confirmed by Phi (PD44).
- The branch waits for Phi's go-ahead to push and open a PR (given: PD43, D27). It already holds `main` after #43 (`0a56015`, no content change).

## Local verify

```bash
git checkout fix/discover-density-header-fold
cd frontend && corepack pnpm install --frozen-lockfile
node node_modules/typescript/bin/tsc -b && node node_modules/vitest/vitest.mjs run
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/public-page-breakpoints.spec.ts e2e/accessibility.spec.ts
```
