# Run report: the declared label and the detection result in one block (D39, 2026-12-04)

- Prompt: `docs/claude/overnight-prompt-label-detection-2026-12-04.md` (Desktop's
  `desktop-prompt-label-detection-2026-12-04.md`).
- Decisions applied: LD1, LD2 (spec), PD65, PD66, PD67 = (a), PD68 = (a).
- Branch: `feat/label-detection-2026-12-04`, from `main` = `0be6453`. **Local only, waiting for Phi's go-ahead.**
- Run fully autonomously from 21:33 (Europe/Paris).

## §0 Live state and baseline

- `git status --short` empty; `main` = `origin/main` = `0be6453`; no open PRs.
- PD66: `git branch -d feat/ai-involvement-filter-2026-12-04 chore/run-skill` deleted both (`7f7aec7`, `6f1688a`);
  neither refused.
- Decisions read from `claude-shared\handoffs\desktop-decisions-2026-11-30.md`: PD67 (a), PD68 (a) → P2 and P3 run, P4
  skipped.
- Baseline on `0be6453`: build 0/0, unit **2057**, integration **486** (measured at the start of this run). Vitest
  1636, Playwright 240, `test:csp` 14 and lint 0/7 are D38's final green run on the same tree (D38's branch tip and the
  merge commit `0be6453` have the same content); not re-run before the first edit.

## P2 One block (LD1, LD2): `ba24625`

- `TrackOriginBlock` (new) replaces the two panels on `PublicTrackPage`: one `section` "How this track was made"
  (`h2`) with two parts, each a `group` named by its `h3`:
  - **"Declared by the creator"**: `DeclaredPart` (was `ProvenancePanel`): the label with its explanation first,
    then the generator, the five parts and the creator's note.
  - **"Detected"**: `DetectedPart` (new, in `AiDetectionPanel.tsx`): the state line first ("75% AI involvement" with
    the meter, or the state's sentence), then verdict, likely generator and stems, then "Automated estimate by SH
    Labs… It can be wrong." in every state, and "What this means". It carries `data-tour="listener-ai-score"`.
- No agree/disagree judgement is computed (O4).
- The header pill `ProvenanceBadge` is unchanged. The creator's view keeps `AiDetectionPanel` unchanged.
- LD-C1: the "Declared by the creator." footnote became the `h3`; the state lines lost their "AI detection:" prefix,
  which the "Detected" `h3` now carries. LD-C2: no declaration → the "Detected" part only.
- Tests: Vitest `TrackOriginBlock.test.tsx` (structure and order, scored, each state with no number, the tour anchor,
  no provenance); `ProvenancePanel.test.tsx` and `AiDetectionPanels.test.tsx` moved to `DeclaredPart`;
  `e2e/ai-detection.spec.ts` checks the block's headings and the estimate note, with axe on the track page in both
  colour projects.

## P3 Human-made scans (PD67 = a): `baa55ad`

- `AiDetectionStates` gains `UnderReview` and `Reviewed`; `HumanScanReview` is None / Open / Resolved.
- `AiDetectionText.ForListener(scan, hiddenReason, review, options)`, on top of `ToPublic`:
  NotScanned → Hidden → **UnderReview** (an open `AiScanScoresHuman` flag) → **Reviewed** (no open flag, a resolved
  one, latest completed scan HumanMade) → `ToPublic` with the verdict nulled when the scan is HumanMade. Both new
  states carry no numbers and no verdict.
- `AiScanReads.HumanScanReviewAsync`: one query for the track's flag statuses. `GetPublicTrackHandler` uses it; it is
  the only public path of the detection field (the SEO payload reads no detection).
- The creator view keeps `ToPublic` (full figures, "Human-made" included); admin views unchanged.
- Frontend: the two states and their lines ("Detection under review." / "Reviewed: the creator's declaration
  stands.").
- LD-C3 (order and edges) and LD-C4 (creator view unchanged, its "This score is public" line is then not exact) are in
  the Decisions Log.
- Help: `listener-ai-detection-score` (verdicts without human-made, the two states, "If the detector disagrees with
  the creator, the result is hidden while our team reviews it."), `listener-ai-labels` tip, `creator-ai-detection`
  tip (what listeners see); the same in the manual.
- Tests: 10 unit cases in `AiDetectionTextTests` (each state, no "Human-made" in any state or confidence, the creator's
  verdict kept); `HumanScanPublicStateTests` (integration, real database): six seeded tracks (open flag; resolved flag;
  no flag; resolved then an AI rescan; open flag with an AI rescan; hidden with an open flag), no "Human-made" in any
  public JSON, the SEO payload identical before, during and after a review, the creator still sees the full figures.

## P4 Rows (PD68): skipped

PD68 = (a), track page only. Rows keep the declared label only.

## P5 Help, docs, records: `2a3a434` (Help) and the records commit

- Help: `listener-ai-labels` step 3 (two parts, declared first); `listener-ai-detection-score` step 1 (the "Detected"
  part); the manual the same. The listener tour's AI score step still resolves (`listener-ai-score` on the "Detected"
  part; Vitest `listenerTour.test.ts` and `ai-detection.spec.ts`).
- Decisions Log: PD65, PD66, LD1, LD2, PD67, PD68, LD-C1 to LD-C4. `frontend.md` note; `ui-reference` inventory row.
- Prompt copied to `docs/claude/overnight-prompt-label-detection-2026-12-04.md`.
- Benchmark (from the prompt): Traxsource shows "Audio origin" with "Analyzed by" vendor chips in one popover;
  SynthCrate separates declared and detected explicitly because every track is AI-made and the declaration is the
  gate (PD38).

## Self-check

One full sequential run after the Help commit (21:54–22:17), all green on the first run; the PD65 rule was not needed.

| Suite | Baseline | Final |
|---|---|---|
| Build | 0 / 0 | 0 errors, 0 warnings |
| `dotnet format --verify-no-changes` | clean | clean |
| Unit | 2057 | **2067** (+10, `AiDetectionTextTests`) |
| Integration | 486 | **489** (+3, `HumanScanPublicStateTests`) |
| `tsc -b` | clean | clean |
| Lint | 0 / 7 | 0 errors / 7 warnings |
| Vitest | 1636 | **1645** (+9, `TrackOriginBlock.test.tsx`) |
| Playwright (both projects, `PLAYWRIGHT_PORT=5180`) | 240 | **240** (existing specs updated, none added) |
| `test:csp` | 14 | 14 |

No drift into §3: detection scoring, thresholds and flag rules, moderation actions, the label rule, the creator and admin
detection views, the "AI label" filter and Discover's density tests are untouched. No new package, no new endpoint.
Help, the manual and the tour are in step (P3 and P5 commits).

## Verify locally

```bash
git log --oneline 0be6453..feat/label-detection-2026-12-04
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~AiDetectionText"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~HumanScanPublicState"
cd frontend && node node_modules/vitest/vitest.mjs run src/features/tracks/__tests__/TrackOriginBlock.test.tsx
PLAYWRIGHT_PORT=5180 node node_modules/@playwright/test/cli.js test e2e/ai-detection.spec.ts
# In the app (run skill): open any public track: one "How this track was made" block, "Declared by the creator" then "Detected".
```

## Observations

- **Local Playwright port.** Another project's Vite dev server was listening on 5173, and Playwright reused it (the
  first run hit a page redirecting to `/my-appointments`). Code didn't stop it; every Playwright run here used
  `PLAYWRIGHT_PORT=5180` (supported by the config since SF3). CI is unaffected.
- **Follow-up for Desktop (LD-C4).** The creator's AI detection view still says "This score is public on your track
  page." while listeners see "Detection under review." A one-line creator notice would fix it; §3 kept the creator view
  out of this run. **Fixed in D40 (PD70), below.**

## D40 (2026-12-04 late evening): the creator-view line (PD70), before the merge

- Prompt: `docs/claude/overnight-prompt-merge-d39-2026-12-04.md` (PD69 go-ahead, PD70 (a)). §0 matched (`0be6453`;
  branch at `21e98d6`, not pushed; no open PRs).
- **Path taken: a small backend change.** The creator's `Public` was built with `ToPublic` (no PD67 states, admin hide
  ignored), so it didn't carry what listeners see. Instead of rebuilding `Public` with the listener rule, which would
  have hidden the creator's percentage, meter and verdict during a review and turned them `Hidden` when an admin hides a
  score, `CreatorAiDetectionResponse` gains **`ListenerState`**, computed by the same `AiDetectionText.ForListener` as
  the public read (D40-C1).
- View (`CreatorAiDetectionPanel`): the line "This score is public on your track page." now depends on `ListenerState`:
  `UnderReview` → "Listeners see "Detection under review." while an admin checks this scan."; `Reviewed` → "Listeners
  see "Reviewed: the creator's declaration stands.""; `Hidden` → no line, the existing hidden-by-admin line says it
  (D40-C2); otherwise unchanged.
- Tests: integration `TheCreatorsListenerState_IsWhatListenersGet_DuringAndAfterAReview_AndWhenHidden` (equal to the
  public `State` before a flag, during and after a review, and when hidden; raw figures kept; another creator 404);
  Vitest: the line for UnderReview, Reviewed, Inconclusive, NotScanned, and none beside the hidden line.
- Help: the `creator-ai-detection` tip now names both listener sentences; manual the same.
- Decisions Log: PD69, PD70, D40-C1, D40-C2; LD-C4 "fixed by PD70".
- Commit `37e497e`. Suites: build 0/0, format clean, unit 2067, integration **490** (+1), `tsc -b` clean, lint 0/7, Vitest 1648 + **1 failed**, Playwright **240**, `test:csp` 14. The failure, outside the change (no notifications file touched): `NotificationLogListPage.test.tsx` › "email body iframe allows top navigation…" read the iframe's `sandbox` before the iframe was in the DOM (the same one-off as D38's first run). PD65: Vitest rerun in full once → **1649/1649**, green; then pushed.
