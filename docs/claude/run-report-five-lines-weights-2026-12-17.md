# Run report: five lines, readable weights, then land PR #81 (D59, PD134–PD139)

Prompt: `docs/claude/overnight-prompt-five-lines-weights-2026-12-17.md` (Desktop's D59). Run by Claude Code on
2026-12-17 from 03:10 to about 05:00 (Europe/Paris), fully autonomous, on PR #81's branch `feat/five-lines-2026-12-16`
(from `3d113c7`). Decisions: PD134–PD139 recorded, PD135 built, D58-C9 resolved; D59-C1, D59-C2. No STOP.
**Merge (PD134):** this records commit is pushed to #81; the run then waits for the 7 required checks on the new head,
checks CodeQL on the PR, edits the PR body once, and merges #81 with a merge commit only if every gate holds. The
outcome (the merge commit, or why #81 stayed open) is in `claude-shared\handoffs\code-instructions-desktop-2026-12-17.md`;
`main` can't carry it here, since this commit precedes the merge.

## 1. What changed

| # | Change | Commit |
|---|---|---|
| 1 | `provenanceLinePaths.ts`: `THIN_STROKE` 0.6 → **1**, `HEAVY_STROKE` 1.45 → **2.4**; new `laneCentre(pitch) = floor(pitch / 2) + 0.5`, used by `laneStrokes` for every lane (AI, person and ticks); comments updated. `ProvenanceLine.tsx`: the unset lane's rule on `laneCentre`. The three helper tests that asserted the old centre move to `laneCentre` (D59-C1) | `42b3bde` |
| 2 | Tests (§5) | `0426889` |
| Records | Decisions Log PD134–PD139, D58-C9 marked resolved, PD133's widths marked superseded, D59-C1 and C2; `frontend.md` "Five lines" rule; this report with its tables and 10 before/after images; the prompt copy | this commit |

Not changed: `index.css` and every token, the components' sizes and pitches (8, 7, 12), row heights, the Parts column,
the key, the row panel, the track page layout, the form preview, the backend, Help. `git grep -n "pitch / 2"` over
`frontend/src` finds no lane centre any more (only `laneCentre`'s own body and comment).

**Help: no Help change.** `git grep -n "0.6\|1.45\|pixel"` over `helpContent.ts`, the user manual and the tours finds no
line width (only the cover-image size, 640×640 pixels). The text says thin and straight, heavy and hand-drawn.

## 2. Step 1: measured before the change and on the change

Method (D59-C2): `rendered2.mjs` on the running app (`start.sh`: real API, plain Vite, the seed track `ef10-check-track`
declared SASAA for the track page and the form; Discover and the chart mocked with AAAAA, HHHHH and SSSSS rows). For each
drawing, one stroke kind is shown at a time and screenshotted; each lane's highest-contrast pixel across its whole width
is taken against the ground, read from the same box with every path hidden (WCAG 2.x luminance). DPR 1 and 2, After
Hours light and dark. First, D58's own `rendered.mjs` was run unchanged on `3d113c7`: it reproduced D58's `rendered.md`
exactly (AI 1.59–3.35:1).

**Before (3d113c7: AI 0.6 px, person 1.45 px, lane centre pitch / 2)**

| Scheme | DPR | Surface | Ground | AI, lowest lane | Person, lowest lane | ≥ 3:1 |
|---|---|---|---|---|---|---|
| light | 1 | Discover, Parts column | #f5f1e8 | 1.59:1 (#afc3df) | 5.13:1 (#b93800) | **Fail** |
| light | 1 | Discover, stacked | #f5f1e8 | 2.71:1 (#6a95d6) | 5.13:1 (#b93800) | **Fail** |
| light | 1 | Chart row | #f5f1e8 | 2.71:1 (#6a95d6) | 5.13:1 (#b93800) | **Fail** |
| light | 1 | Track page | #f5f1e8 | 1.59:1 (#afc3df) | 5.13:1 (#b93800) | **Fail** |
| light | 1 | Form preview | #fffdf7 | 1.62:1 (#b6cbe9) | 5.69:1 (#b93800) | **Fail** |
| light | 2 | Discover, Parts column | #f5f1e8 | 2.29:1 (#7fa3d9) | 5.13:1 (#b93800) | **Fail** |
| light | 2 | Discover, stacked | #f5f1e8 | 2.29:1 (#7fa3d9) | 5.13:1 (#b93800) | **Fail** |
| light | 2 | Chart row | #f5f1e8 | 2.29:1 (#7fa3d9) | 5.13:1 (#b93800) | **Fail** |
| light | 2 | Track page | #f5f1e8 | 2.29:1 (#7fa3d9) | 5.13:1 (#b93800) | **Fail** |
| light | 2 | Form preview | #fffdf7 | 2.36:1 (#84a9e0) | 5.69:1 (#b93800) | **Fail** |
| dark | 1 | Discover, Parts column | #19161d | 1.73:1 (#2c4160) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 1 | Discover, stacked | #19161d | 3.35:1 (#406da3) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Chart row | #19161d | 3.35:1 (#406da3) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Track page | #19161d | 1.73:1 (#2c4160) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 1 | Form preview | #211d26 | 1.74:1 (#324666) | 7.09:1 (#ff8a4d) | **Fail** |
| dark | 2 | Discover, Parts column | #19161d | 2.76:1 (#39608e) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 2 | Discover, stacked | #19161d | 2.76:1 (#39608e) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 2 | Chart row | #19161d | 2.76:1 (#39608e) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 2 | Track page | #19161d | 2.76:1 (#39608e) | 7.66:1 (#ff8a4d) | **Fail** |
| dark | 2 | Form preview | #211d26 | 2.68:1 (#3d6393) | 7.09:1 (#ff8a4d) | **Fail** |

HHHHH strip, Parts column: the smallest background run between two adjacent lanes, across the strip's width:

| Scheme | DPR | Smallest gap (device px) |
|---|---|---|
| light | 1 | 4 |
| light | 2 | 9 |
| dark | 1 | 4 |
| dark | 2 | 9 |

**After (42b3bde: AI 1 px, person 2.4 px, lane centre floor(pitch / 2) + 0.5)**

| Scheme | DPR | Surface | Ground | AI, lowest lane | Person, lowest lane | ≥ 3:1 |
|---|---|---|---|---|---|---|
| light | 1 | Discover, Parts column | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 1 | Discover, stacked | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 1 | Chart row | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 1 | Track page | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 1 | Form preview | #fffdf7 | 6.41:1 (#0b57c9) | 5.69:1 (#b93800) | Pass |
| light | 2 | Discover, Parts column | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 2 | Discover, stacked | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 2 | Chart row | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 2 | Track page | #f5f1e8 | 5.78:1 (#0b57c9) | 5.13:1 (#b93800) | Pass |
| light | 2 | Form preview | #fffdf7 | 6.41:1 (#0b57c9) | 5.69:1 (#b93800) | Pass |
| dark | 1 | Discover, Parts column | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Discover, stacked | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Chart row | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Track page | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 1 | Form preview | #211d26 | 6.74:1 (#5aa9ff) | 7.09:1 (#ff8a4d) | Pass |
| dark | 2 | Discover, Parts column | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 2 | Discover, stacked | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 2 | Chart row | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 2 | Track page | #19161d | 7.29:1 (#5aa9ff) | 7.66:1 (#ff8a4d) | Pass |
| dark | 2 | Form preview | #211d26 | 6.74:1 (#5aa9ff) | 7.09:1 (#ff8a4d) | Pass |

HHHHH strip, Parts column: the smallest background run between two adjacent lanes, across the strip's width:

| Scheme | DPR | Smallest gap (device px) |
|---|---|---|
| light | 1 | 3 |
| light | 2 | 7 |
| dark | 1 | 3 |
| dark | 2 | 7 |

**Every AI and person lane renders at its exact token colour after the change** (the brightest pixel *is* `#0B57C9`,
`#5AA9FF`, `#B93800`, `#FF8A4D`): lowest 5.13:1, light person line on the canvas, the same as the specified-colour table
of D58 §2 for that ground. No pair under 3:1: no STOP.

**No two lanes touch.** Analytically, `pitch − 2 × (wobbleAmplitude(pitch) + HEAVY_STROKE / 2)`:

| Pitch | Where | Lane centre | Person stroke | Wobble amplitude | Gap | ≥ 1.5 |
|---|---|---|---|---|---|---|
| 7 | stacked rows, charts | 3.5 | 2.4 | 1.26 | 2.08 | yes |
| 8 | Parts column | 4.5 | 2.4 | 1.44 | 2.72 | yes |
| 12 | track page, form | 6.5 | 2.4 | 2.16 | 5.28 | yes |

Measured on an HHHHH strip in the Parts column (the smallest background run between two adjacent lanes across the
strip): 3 device px at 1× and 7 at 2× (before: 4 and 9).

## 3. Step 3: the committed build

After the full suite, the same script ran again on the committed build (`0426889`, app restarted): its table is
**identical** to Step 1's "after" table, line for line (every lane at its token colour; gaps 3 and 7 device px). Output
kept as `step3.md` in `claude-shared/handoffs/d59-five-lines-weights/`, with `before.md`, `after.md`, the script and
the gap computation.

## 4. Screenshots

`docs/claude/run-report-five-lines-weights-2026-12-17/`: 10 images, each one surface in one scheme, before (`3d113c7`)
and after (PD135) side by side, at device scale 1 (where the difference shows most), on the running app with the same
mocked rows as D58's screenshots:

| Surface | Light | Dark |
|---|---|---|
| Discover at 1280 (Parts column), first three rows | `light-discover-1280.png` | `dark-discover-1280.png` |
| Discover at 390 (strip under the creator) | `light-discover-390.png` | `dark-discover-390.png` |
| Top 100 chart at 1280 (strip under the creator) | `light-chart-1280.png` | `dark-chart-1280.png` |
| Track page, "Declared by the creator" | `light-track-1280.png` | `dark-track-1280.png` |
| Provenance form, live preview | `light-form-1280.png` | `dark-form-1280.png` |

The before images show the AI lines pale (`#AFC3DF` on the light canvas, `#2C4160` on dark); the after images show them
in the token colours. The person line is visibly heavier, so the weight cue holds at a glance.

## 5. Tests

| Suite | Before (`3d113c7`, rerun) | After (`0426889`) | Delta |
|---|---|---|---|
| Unit | 2425 | 2425 | 0 (no C# change) |
| Integration | 673 | 673 | |
| Vitest | 1978 | 1985 (179 files) | +7 |
| Playwright (light + dark) | 362 | 364 | +2 |
| CSP | 16 | 16 | |
| Lint, raw palette | 0 errors / 7 warnings, ok (198) | 0 errors / 7 warnings, ok (198) | |
| Entry bundle (gzip) | 300.1 KB | 300.0 KB (−0.1), budget 325 KB | |

New: `provenanceLinePaths.test.ts` "five-lines weights (D59 PD135)" (widths; the cap at a small pitch; `laneCentre`
values and always on a half pixel; every AI stroke and tick on the centre; the no-touch inequality at 7, 8 and 12);
`ProvenanceLines.test.tsx` (stroke-width attributes 1 and 2.4 in a strip and a single line; the unset rule at
`laneCentre`); `track-row-tag.spec.ts` (computed stroke widths 1px and 2.4px on Discover at 1280). The rendered contrast
stays a session measurement (anti-aliasing varies by machine). Forced-colours, axe, overflow and skeleton tests
unchanged and green.

Both full runs were green on their first run (baseline 03:29–03:58, branch 04:06–04:33); PD65 not needed.

## 6. Benchmark

WCAG 2.2 SC 1.4.11 Non-text Contrast: graphical objects needed to understand content at 3:1 against adjacent colours.
The Understanding document notes that anti-aliasing can render thin lines "with a much fainter color than the actual
color defined in the underlying CSS", and calls avoiding particularly thin lines best practice
([Understanding 1.4.11](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast)). PD135 meets that best practice:
the rendered colour now equals the specified colour. SC 1.4.1 Use of Color: colour stays one cue of three (weight 2.4×,
shape) ([Understanding 1.4.1](https://www.w3.org/WAI/WCAG22/Understanding/use-of-color)). The lines duplicate text
nearby, so 1.4.11 is a quality bar here, not the only access path.

## 7. Deviations

1. **The fix commit includes three test edits** (D59-C1): the existing helper tests asserted `pitch / 2`; moving them to
   `laneCentre` in the same commit keeps every commit green. The new tests are in `test(ui)`.
2. **The "new" measurement of Step 1 ran on the fix commit itself** (`42b3bde`, committed before measuring) rather than a
   throwaway commit: it is the same change, and Step 3 re-measured it after the full suite.
3. **Screenshots are before/after pairs in one image per surface and scheme** (10 images, under the cap of 12).

## 8. Open decisions

None from this run. PD139 (a per-part filter) waits on a Desktop spec.

## 9. Known gaps

- The rendered contrast depends on the lane's top sitting on a whole CSS pixel. It does in every caller today (measured:
  every lane at its exact colour); a future caller that centres a strip at a fractional offset (for example
  `items-center` in an odd-height box) would blur the 1 px line again. `frontend.md` says so.
- The rendered measurement isn't a committed test (by the prompt: machine-dependent).

## 10. Verify locally

```bash
git checkout main && git pull --ff-only          # after the merge; or the branch before it
cd frontend
node node_modules/vitest/vitest.mjs run src/features/tracks
node node_modules/@playwright/test/cli.js test e2e/track-row-tag.spec.ts
cd .. && bash .claude/skills/run-synthcrate-app/start.sh
node ../claude-shared/handoffs/d59-five-lines-weights/rendered2.mjs "check"   # the rendered table; app on 5099
bash .claude/skills/run-synthcrate-app/stop.sh
```
