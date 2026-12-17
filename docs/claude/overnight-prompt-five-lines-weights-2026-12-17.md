# Overnight prompt: five lines, readable weights, then land PR #81 (D59, 2026-12-17)

**Requester:** Phi, through the status page's Decisions tab, submitted 2026-12-17 03:06: G8 → **PD134** ("Code applies
your N36 to N39 answers on the same branch", with the comment "merge them on your own. you have my permission"), N36 →
**PD135** (AI line 1 px with the lanes offset half a pixel, person line raised to 2.4 px), N37 → **PD136** (the column
word stays "Parts"), N38 → **PD137** (a track without provenance leaves the cell empty), N39 → **PD138** (chart and
creator rows stay 92 px tall), N40 → **PD139** (a per-part filter gets a Desktop spec, nothing built; not part of this
run). Origin: Code's `claude-shared\handoffs\code-instructions-desktop-2026-12-16b.md` §2 and §3. Facts read by Desktop
from the branch `origin/feat/five-lines-2026-12-16` at `3d113c7`, 2026-12-17 (read-only).
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing merged.
**GitHub (PD134):** this run continues PR #81 on its existing branch: push fast-forward commits to
`feat/five-lines-2026-12-16`, then **merge #81 with a merge commit on the 7 required checks**, but only if every local
suite is green, Step 1 and Step 3 pass, the 7 checks pass on the new head, no CodeQL alert is new on the PR and no STOP
was hit. Any of those fails → leave #81 open, don't merge, report. Never push to `main`, never force-push, never write a
closing keyword followed by `#<number>`. Nothing else on GitHub: no new PR, no comment, Dependabot PRs untouched, the
remote branch is not deleted. (One edit of #81's body is allowed, to add the weights note, §6.)
Phi's comment on G8 said "merge them on your own", while the option he ticked said "you merge". Desktop reads the comment
as the instruction, because it is explicit and names the permission. The gates above still apply. Merge permission is
used up by this merge.
**Deploying: not part of this run.** No production infrastructure; CD stays disabled (`docs/infra/cd.yml.inherited`).

```bash
git status --short          # first. Dirty → `chore: checkpoint before five-lines-weights` commit, never a stash
git fetch --prune origin
git checkout feat/five-lines-2026-12-16 && git pull --ff-only    # continue the PR's branch; do not branch from main
```

## 0. Live-state check (STOP and report if it differs)
```bash
git rev-parse --short main                       # 3b23384   (one ref per call)
git rev-parse --short origin/main                # 3b23384
git rev-parse --short HEAD                       # 3d113c7   (the branch)
git rev-parse --short origin/feat/five-lines-2026-12-16      # 3d113c7
gh pr view 81 --json state,mergeStateStatus,headRefOid --jq '"\(.state) \(.mergeStateStatus) \(.headRefOid[0:7])"'
                                                 # OPEN … 3d113c7; a different head or a closed PR → STOP
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'
                                                 # 81 and Dependabot's (#56, #63, #74, #76); any other author → STOP
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** on the branch `3d113c7` (rerun once, one step after another): unit 2425, integration 673, Vitest 1978,
Playwright 362, `test:csp` 16, lint 0 errors / 7 warnings (raw-palette ok), entry 300.1 KB of 325 KB. Vite 8 allows one
dev server per project: stop any running one before Playwright starts its own, or set `PLAYWRIGHT_BASE_URL`.

## 1. Decisions
**Made (don't reopen; record them in the Decisions Log with these numbers, or the next free ones if taken):**
- **PD134** (G8): apply the answers on #81's branch, then merge #81 on the gates above.
- **PD135** (N36): the AI line is **1 px**, its lane centre moved to a half pixel; the person line is **2.4 px**. This
  changes PD133's weights (0.6 and 1.45 px) and keeps its rule (colour, weight and shape; weight ratio 2.4×).
- **PD136** (N37): the column header stays "Parts" (D58-C2 confirmed). **PD137** (N38): no provenance → empty cell
  (D58-C4 confirmed). **PD138** (N39): chart and creator rows stay as built, 92 px, strip under the creator line
  (D58-C3 confirmed). None of the three changes code.
- **PD139** (N40): the per-part filter gets a Desktop spec. **Not part of this run; build nothing for it.**
- D58-C9 is resolved by PD135. D58-C1, C5 to C8 stand.
- PD65 (one red → one full rerun, then STOP).

**Open (flag, never guess):** if the new weights measure under 3:1 rendered anywhere (Step 1) or two lanes touch → STOP
and report the numbers. Don't pick another weight yourself (the other measured options were 0.8 px and "1 px with
1.45 px person"; Phi chose neither).

## 2. Why the AI line looked faint (context, from D58 §3)
The colour passes (lowest 4.61:1), but a 0.6 px stroke centred on a whole pixel boundary is anti-aliased across two pixel
rows at about 30 percent each, so it renders at 1.59 to 3.35:1. Lanes today are centred at `pitch / 2`: 4 at pitch 8
(Parts column), 3.5 at pitch 7 (stacked rows, already on a half pixel, which is why 390 px measured better), 6 at pitch 12
(track page and form). A 1 px line centred on a half pixel covers one whole pixel row (at 2× density, two device rows
exactly), which Code measured at 5.78:1 (light) and 7.29:1 (dark) everywhere. The person line is raised to 2.4 px so the
weight cue stays about as strong as before (2.4×) instead of falling to 1.45×.

## 3. The change

**Today** (`3d113c7`, `frontend/src/features/tracks/components/provenanceLinePaths.ts`):
```ts
/** Stroke widths in CSS px (the strokes don't scale with the drawing). */
export const THIN_STROKE = 0.6;
export const HEAVY_STROKE = 1.45;
/** No stroke is wider than this share of the lane pitch, so adjacent heavy lines never touch. */
export const STROKE_CAP = 0.52;
/** The hand-drawn wobble's largest offset from the lane's centre, as a share of the pitch. */
export const WOBBLE_SHARE = 0.18;
...
export function wobbleAmplitude(pitch: number): number {
  return Math.min(WOBBLE_SHARE * pitch, Math.max(0, (pitch - strokeWidth("person", pitch)) / 2 - 0.5));
}
...
export function laneStrokes(origin: PartOrigin, seed: number, width: number, pitch: number): LaneStroke[] {
  const y = pitch / 2;
```
`ProvenanceLine.tsx:23` draws the unset lane's rule at `M0 ${pitch / 2}H${width}`.

**Step 1, measure first (no code change yet).** Reuse Code's D58 scripts in `claude-shared\handoffs\d58-five-lines\`
(`rendered.mjs`, `widths.ts`, `shots.mjs`; copy them to the session scratchpad, don't edit the originals). On the local
app with the seed track, measure the **current** build once (it must reproduce `rendered.md`: 1.59 to 3.35:1 for the AI
line), then apply the Step 2 change in a scratch commit and measure the **new** build the same way: the brightest pixel
of each lane against the row ground, at DPR 1 and 2, light and dark, in the Parts column (1280), stacked rows (390),
chart rows, the track page (pitch 12) and the form preview (pitch 12).
- Every AI and person lane must render **≥ 3:1** (WCAG 1.4.11). Any pair under 3:1 → STOP, report the table.
- No two adjacent lanes touch: for every pitch in use (7, 8, 12), assert analytically
  `pitch − 2 × (wobbleAmplitude(pitch) + HEAVY_STROKE / 2) ≥ 1.5` and check one screenshot of an `HHHHH` track at the
  Parts column. Under 1.5 px → STOP (the cap `0.52 × pitch` and `wobbleAmplitude` already adapt, but check).
- Record both tables (before and after) in the run report.

**Step 2, the change:**
- `provenanceLinePaths.ts`: `THIN_STROKE = 1`, `HEAVY_STROKE = 2.4`; add
  `export function laneCentre(pitch: number): number { return Math.floor(pitch / 2) + 0.5; }` with a comment (a 1 px line
  centred on a half pixel fills one pixel row; D58-C9, PD135); `laneStrokes` uses `const y = laneCentre(pitch);`; update the
  file's header comment and the `STROKE_CAP` comment if they quote the old widths. The tick marks (`tick`) take
  `THIN_STROKE` and stay as they are otherwise.
- `ProvenanceLine.tsx:23`: the unset lane's rule uses `laneCentre(pitch)` instead of `pitch / 2`.
- No other file draws a lane centre: `git grep -n "pitch / 2"` over `frontend/src` after the change must show none in
  the five-lines files.
- No change to `index.css`, the tokens, any component's size or pitch, the row heights, the column, the key, the Help
  text (it says "thin and straight", "heavy and hand-drawn", not widths; re-read `helpContent.ts` and the manual with
  `git grep -n "0.6\|1.45\|pixel"` to confirm none quotes a width, and fix any that does).
- **Commit:** `fix(ui): AI line 1 px on the pixel grid, person line 2.4 px`

**Step 3, check again on the real build** (the same script, now against the committed change): the tables must equal
Step 1's "new" table. Take before/after screenshots (Discover 1280 and 390, a chart row, a track page, the form; light
and dark; at most 12 images) into `docs/claude/run-report-five-lines-weights-2026-12-17/`.

## 4. Tests
- **Vitest** `frontend/src/features/tracks/__tests__/provenanceLinePaths.test.ts` (extend): `strokeWidth("ai", 8)` is 1 and
  `strokeWidth("person", 8)` is 2.4; a small pitch is still capped at `0.52 × pitch` (the existing cap test, with the
  new widths); `laneCentre(8)` is 4.5, `laneCentre(7)` is 3.5, `laneCentre(12)` is 6.5; every `ai` stroke's path sits on
  `laneCentre(pitch)` (the existing wobble test at line ~127 moves from `pitch / 2` to `laneCentre(pitch)`); the
  no-touch inequality of Step 1 holds for pitch 7, 8 and 12.
- **Vitest** `ProvenanceLines.test.tsx`: an AI stroke has `stroke-width="1"` and a person stroke `stroke-width="2.4"`;
  the unset lane's rule sits at `laneCentre`.
- **Playwright** (extend the existing five-lines assertions in `frontend/e2e/track-row-tag.spec.ts`): on Discover at 1280,
  the `[data-kind="ai"]` path's computed `stroke-width` is `1px` and the `[data-kind="person"]` path's is `2.4px`.
  Keep the forced-colours and axe tests as they are. (The rendered-contrast measurement stays a session script, not a
  committed test: anti-aliasing varies across machines.)
- Full suite as in §0; PD65 for one red test. **Loading, error and empty states** are unchanged (the strip's footprint
  didn't change: the skeleton tests stay green).
- **Commit:** `test(ui): five-lines weights`

## 5. Do not touch
- Never push to `main` directly or force-push; never push `chore/extraction` or commit `c2508a9` (the repo is public);
  no new PR; Dependabot PRs untouched; the remote branch isn't deleted. CD stays disabled; no deploy.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.
- The line colour tokens and every other token value; `AppThemeScope`; the After Hours palette (PD130).
- The Parts column word, the empty cell, chart and creator row heights, the key, the row panel's words, the track page
  layout, the form preview (PD136 to PD138): confirmed as built.
- The backend (`partOrigins`, `ProvenanceOriginCode`): no change, no migration, no endpoint.
- Labels and wording (`CLASSIFICATION_LABELS`, `ORIGIN_SHORT_LABELS`, `PART_SHORT_LABELS`), the four validation messages,
  the detected part, nginx, the CSP, `TrackGenre.test.tsx`.

## 6. Constraints
No new npm or NuGet packages. TypeScript strict, no `any`. RTK Query for all data; no `useEffect` for data fetching.
Explicit C# types (no C# change expected; if one turns out necessary → STOP). Tailwind only, no inline `style`; SVG
stroke widths stay attributes; raw-palette guard stays green. Never log PII. No secrets in source. Tests ship with the
change; build and test after each step; never stack a step on a red build. One edit of #81's body is allowed: add a line
"Weights follow PD135: AI 1 px, person 2.4 px" (no closing keyword, no other text change).

## 7. Help
**No Help change** if the grep in Step 2 finds no width in `helpContent.ts`, `frontend/public/user-manual/index.html` or
the tour steps (expected: the text says thin, heavy, straight and hand-drawn only). If one quotes a width, fix it in all
three and say so.

## 8. Benchmark
WCAG 2.2 1.4.11 Non-text Contrast (3:1 for graphical objects needed to understand content; the lines duplicate text, so
this is a quality bar, not the only access path) and 1.4.1 Use of Color. Cite the Understanding pages you used. No
peer-store claim from memory.

## 9. Do not build blind
The per-part filter (PD139: a Desktop spec comes first), an artwork lane, Solo or any generative audio, a different
column or row layout, any further weight experiments. Fully specified elsewhere (D58 prompt §8); not built here.

## 10. Self-check, then finish
Clean build (`dotnet build SynthCrate.slnx -c Release`; `cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test`);
unit, integration, Vitest and Playwright green (or PD65's one rerun green); `test:csp` 16; `dotnet format SynthCrate.slnx
--verify-no-changes`; lint 0 errors and raw-palette ok; entry ≤ 325 KB (record the delta); Step 1 and Step 3 tables
equal and ≥ 3:1; no inline styles; `git diff --stat origin/feat/five-lines-2026-12-16` shows only the files named here,
tests and docs; Help line stated.
Then: Decisions Log rows in `docs/claude/architecture.md` (PD134 to PD139; D58-C9 marked resolved; any D59-Cn); the
"Five lines" paragraph of `docs/claude/frontend.md` (line 544: "Weight: AI 0.6 px, person 1.45 px" → AI 1 px, person 2.4 px,
lane centred on a half pixel); run report `docs/claude/run-report-five-lines-weights-2026-12-17.md` (the two contrast
tables, the no-touch numbers, screenshots, local verify commands, and whether #81 merged and why not if it didn't); copy
this prompt to `docs/claude/overnight-prompt-five-lines-weights-2026-12-17.md`; commit `docs(ui): D59 records for
five-lines weights`. Push (fast-forward), wait for the 7 required checks on the new head, check CodeQL on the PR, edit
the PR body once (§6), then merge #81 with a merge commit. After the merge: post-merge CI and CodeQL on the merge commit
(full SHA for `gh run list --commit`), `git checkout main && git pull --ff-only && git branch -d
feat/five-lines-2026-12-16`. A new CodeQL alert on the PR or the merge commit → don't merge (or report it, if already
merged).

**End:** `claude-shared\handoffs\code-instructions-desktop-2026-12-17.md` (result, the merge commit or why #81 stayed
open, checks, the new baseline on `main`, the two contrast tables, Code decisions, questions for Phi, the README row
verbatim, facts for the next §0), one handoff block, `log.md` lines.

**Commits, in order:** `fix(ui): AI line 1 px on the pixel grid, person line 2.4 px` · `test(ui): five-lines weights` ·
`docs(ui): D59 records for five-lines weights`
