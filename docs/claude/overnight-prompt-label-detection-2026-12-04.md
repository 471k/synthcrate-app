# Overnight prompt: the declared label and the detection result in one block (D39, 2026-12-04)

**Requester:** Phi ("give instructions code", 2026-12-04 21:22; picked "Label + detection" at 21:19). · **Origin:** the
roadmap's "combine detection with the label" item (D31 §3), PD38. Facts read by Desktop from `main` at `0be6453`,
2026-12-04 ~21:20. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that phase and anything
depending on it: record why and continue.
**Pending decisions:** PD67 (how a "human-made" scan shows publicly) and PD68 (track page only, or rows too) are on form
sheet `2026-12-04k`. **Read `claude-shared\handoffs\desktop-decisions-2026-11-30.md` first.** P3 needs PD67 and P4 needs
PD68 = (b); if the answer isn't recorded there, skip that phase, keep today's behaviour, and record "waiting for PD67/PD68".
**GitHub:** **local only** (no go-ahead). Record "waiting for Phi's go-ahead". Never write a closing keyword followed by
`#<number>`.
**Test rule (PD65):** a test outside the change that fails once → rerun the affected suites in full once; continue only if
that run is entirely green; record both failures and add them to the watch list. The known flaky
`e2e/scroll-restoration.spec.ts` may be rerun alone once.

## 0. Before anything
```bash
git status --short                                   # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # 0be6453 twice
gh pr list --state open --json number                # []
git branch -d feat/ai-involvement-filter-2026-12-04 chore/run-skill   # PD66 (safe delete; if one refuses, record it and go on)
```
Branch `feat/label-detection-2026-12-04` from `main`. Baseline: unit 2057, integration 486, Vitest 1636, Playwright 240,
`test:csp` 14, lint 0/7. Red (after the PD65 rule) → STOP. Run report `docs/claude/run-report-label-detection-2026-12-04.md`.

## 1. Facts (from `0be6453`)
| # | Fact | Where |
|---|---|---|
| F1 | Track page renders `ProvenancePanel` ("How this track was made": label + explanation, generator, five parts, disclosure, "Declared by the creator.") then a separate `AiDetectionPanel` ("AI detection": "N% AI involvement", meter, "Verdict: …", likely generator, stems, "Automated estimate by SH Labs…"). | `features/tracks/components/PublicTrackPage.tsx:58-59`; `ProvenanceBadge.tsx:30-58`; `AiDetectionPanel.tsx` |
| F2 | `PublicAiDetectionResponse(State, AiInvolvementPercent, Verdict, LikelyGenerator, VocalsAiPercent, InstrumentalAiPercent, PartialAnalysis, AnalyzedSeconds, ScannedAt, DetectorVersion)`; `State` ∈ Scored, Inconclusive, NotScanned, Hidden; numbers only when Scored; latest completed scan. | `Contracts/Responses/AiDetectionResponses.cs:1-18`; `Application/AiDetection/AiDetectionText.cs` |
| F3 | `AiDetectionText.Verdict`: HumanMade → **"Human-made"**, PureAi → "Fully AI-generated", ProcessedAi → "AI-generated, processed". The panel prints "Verdict: {verdict}", so "Human-made" can appear publicly next to a creator's AI declaration, against PD38 ("human-made is never a public label; it is a moderation state"). | `AiDetectionText.cs:50-56`; `AiDetectionPanel.tsx:79` |
| F4 | A scan scoring human opens a `ModerationFlag` of type `AiScanScoresHuman` (one open at a time). Flags are `Open` or `Resolved` (`Resolve()` records no outcome). The creator can request a review (AD8). | `Application/AiDetection/AiScanFlagRules.cs:25-27`; `Domain/Entities/ModerationFlag.cs:31-34`; `Domain/Moderation/ModerationFlagType.cs:17-21` |
| F5 | Public track read: `GetPublicTrackHandler`. Row payloads carry the declared label (`aiClassification`, D37) but no detection. | `Application/Tracks/ProvenanceQueries.cs:87-119`; `Contracts/Responses/PlayResponses.cs` |

## 2. Decisions
| ID | Decision | By | Phase |
|---|---|---|---|
| LD1 | **One block on the track page**, heading "How this track was made", two labelled parts: **"Declared by the creator"** (today's provenance content, label first) and **"Detected"** (today's detection content, condensed: the state line, then the details). The detection text always says it's an automated estimate that can be wrong. No "agrees / disagrees" judgement is computed (thresholds are open, O4). | Desktop spec (D39) | P2 |
| LD2 | Accessible structure: one `section` with an `h2`, two `h3`s; the meter keeps its accessible name; `data-tour` anchors stay (move `listener-ai-score` to the "Detected" part). | Desktop spec | P2 |
| PD67 | per the form (recorded answer) | Phi | P3 |
| PD68 | per the form (recorded answer) | Phi | P4 |

## 3. Do not touch
Detection scoring, thresholds and the flag rules; moderation actions and their audit; the label rule (AS1/PD54); the
creator and admin detection views; the "AI label" filter; Discover's layout and density tests; `main` directly,
pushes, PRs; `chore/extraction`, `chore/codeql-and-local-redis`, `c2508a9`; CD.

## 4. Constraints
No new packages. MediatR + FluentValidation; no new endpoint. Public reads stay through `CatalogVisibility`. Never log
PII. RTK Query; no `useEffect` for data. TypeScript strict, no `any`. Explicit C# types. Tests with every change.

## P2. One block (LD1, LD2) — first phase (numbering kept from the spec; there is no P1)
Merge the two panels into one component (e.g. `TrackOriginBlock`) used by `PublicTrackPage`; keep `ProvenanceBadge`
(header pill) as is. Content unchanged except layout and headings. **Tests:** Vitest for each detection state inside the
block (Scored, Inconclusive, NotScanned, Hidden) and with no provenance; axe on the track page (Playwright). **Commit:**
`feat(tracks): declared label and detection in one block`.

## P3. Human-made scans (PD67) — skip if unanswered
- **(a) Under review, then the outcome:** `PublicAiDetectionResponse.State` gains `UnderReview` (an open
  `AiScanScoresHuman` flag on the track: no numbers, no verdict) and `Reviewed` (no open flag, a resolved one exists,
  and the latest completed scan's prediction is HumanMade: no numbers, no verdict). The public `Verdict` is never
  "Human-made" (null instead) in any state. Texts: "Detection under review." / "Reviewed: the creator's declaration
  stands." The creator and admin views keep the full figures. Integration tests: each state from seeded scans and flags;
  "Human-made" never in any public payload; JSON-LD/SEO description unchanged.
- **(b) Keep as today:** no change; Decisions Log notes PD38's wording is superseded for detection.
- **(c) Neutral wording:** public verdict for HumanMade becomes "Low AI signal"; score stays. Tests accordingly.
**Help:** `listener-ai-detection-score` and `listener-ai-labels` (and the manual) describe the states that now exist;
for (a), add "If the detector disagrees with the creator, the result is hidden while our team reviews it." **Commit:**
`feat(ai-detection): how a human-made scan shows publicly (PD67)`.

## P4. Rows (PD68) — only if PD68 = (b)
Row payloads gain `DetectionState` and `AiInvolvementPercent` (only when Scored and allowed by PD67's rule) with one
batched query per list (no N+1; test the query count stays constant per page); the row toggletip adds "Detected: N %
AI" / the state line. If PD68 = (a) or unanswered: skip. **Commit:** `feat(tracks): detection state in track rows (PD68)`.

## P5. Help, docs, records
Help (definition of done): `listener-ai-labels` step 1 describes the one block (declared label, then detection);
`listener-ai-detection-score` points to the "Detected" part; manual: same; tours: the listener tour's AI score step
target (`listener-ai-score`) still resolves. Decisions Log LD1, LD2, PD67, PD68 (as answered), Code's own;
`frontend.md` note. Copy this prompt to `docs/claude/overnight-prompt-label-detection-2026-12-04.md`. **Commit:**
`docs(help): one block for the label and detection`, `docs(claude): record the label and detection block`.
**Benchmark:** Traxsource shows "Audio origin" with "Analyzed by" vendor chips in one popover; SynthCrate separates
declared and detected explicitly because every track is AI-made and the declaration is the gate (PD38).

## Close
Self-check (all suites incl. `test:csp`, format, `tsc -b`, lint, PD65 rule followed, no drift into §3, Help updated).
`claude-shared\handoffs\code-report-label-detection-2026-12-04.md` (PD66 result, which PD67/PD68 branches ran or were
skipped, README row verbatim, "waiting for Phi's go-ahead"), handoff refresh, log lines.
