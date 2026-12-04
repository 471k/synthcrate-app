# Run report: "AI involvement" filter on Discover (D37, 2026-12-04)

- Prompt: `docs/claude/overnight-prompt-ai-involvement-filter-2026-12-04.md`.
- Run by Claude Code, fully autonomous, 16:50–17:50 (Europe/Paris), right after D36.
- Branch `feat/ai-involvement-filter-2026-12-04`, cut from `main` = `origin/main` = `49055e5` (D36's merge, PR #51).
- **Local only: waiting for Phi's go-ahead.**

## §0 Live state and baseline

Live state:
- `git status --short`: empty;
- `main` = `origin/main` = `49055e5`;
- no open PRs.

| Suite | Expected | Baseline on `49055e5` |
|---|---|---|
| Unit | 2051 | 2051 |
| Integration | 483 | 483 |
| Vitest | 1630 | 1630 |
| Playwright | 232 | 231 + 1 timeout under load* |
| `test:csp` | 14 | 14 |
| Lint | 0 errors / 7 warnings | 0 / 7 |
| `tsc -b` | clean | clean |

\* `accessibility.spec.ts:232` ("every SPA page renders the After Hours palette and passes axe", chromium-light) hit
its 30 s timeout on `page.goto("/login")`. The integration suite was running at the same time. Re-run alone, it passed in
25.5 s. I read this as a tight-budget flake, not red, so no STOP.

## P1 API (AI1, AI2): `c1ae75e`

- `GetPublicTrackListQuery` gains `Classification` (last optional parameter).
  - The handler filters `t.Provenance != null && t.Provenance.AiClassification == value` (enum parsed ignore-case).
  - The validator accepts `AiClassification` names, ignore-case. Anything else is 422, "Unknown AI involvement filter."
- The endpoint takes `?classification=`. The AllowAnonymous row's parameter list is updated in the same commit.
- `ChartTrackResponse` appends `string? AiClassification = null` as its last optional parameter.
  - There are only two `new ChartTrackResponse(` call sites: `ChartTracks.Map` (browse, genre, creator, staff picks) and the
    chart projection. Both set it.
- Tests:
  - unit, the validator: `FullyAi`, `aiassisted`, `AIASSISTED` and null are valid; `Human` and `x` are not.
  - integration, 3 new tests: only matching tracks; tracks without provenance left out; combinations with genre (child
    genre), vocals, generator and sort; 422 on `Human` and `x`; a taken-down Fully AI track stays absent.
  - integration, the row payload test now checks `aiClassification` on the list, genre, creator, chart and staff picks
    (public and admin), and null on a track without provenance.

## P2 Discover and rows (AI2–AI5): `0a4406a`

- **The select:** "AI involvement" with All / Fully AI / AI-assisted, using the existing `CLASSIFICATION_LABELS`.
  - URL `?classification=`. An unknown value counts as none and is never sent.
  - Chip "AI involvement: Fully AI". It counts toward "Filters (n)" and "Clear all".
  - A filtered view is `noindex,follow`, through the existing rule.
  - The announcement key includes the new filter.
- **Grid:** `page-md:grid-cols-3 page-lg:grid-cols-[repeat(4,minmax(0,1fr))_minmax(10rem,auto)]`.
- **Row toggletip:** "Fully AI" or "AI-assisted" is its first line when known. With null there is no line.
- **D37-C1, a deviation that needs Phi:** the inline row shows only the hint's first clause, "From the creator's
  declaration.". The Filters sheet shows the full AI3 sentence.
  - Measured at 1100, 1280, 1440 and 1920 px, the column is 215–228 px wide. The full sentence wraps to three lines there
    (48 px against Made with's 16 px).
  - That moved the list from y = 270 to 302, which leaves 10 rows above the fold, not 11.
  - The D26 density test must pass unchanged (§3), and AI4 asks for the same height, so the row keeps one line of hint.
  - With the short hint, the list starts at 270 again at every width and the row is 88 px.
  - The definition stays in Help (`listener-ai-labels`) and in the row toggletip's label line.
  - Alternatives for Phi:
    - accept 10 rows and the full sentence;
    - a different one-line hint;
    - an info toggletip next to the label (it would need its own height check).
- **The 800 px breakpoint test** ("one row of four selects from 800") now expects three columns: Genre, Made with and
  Vocals, then AI involvement and Sort. AI4 makes that layout intended. The 11-row and edge-alignment tests are
  **unchanged** and pass.
- Tests:
  - Vitest: +5 Discover tests (options and hint; URL write, reset, API, All clears; chip, Clear all, noindex; unknown
    value; phone sheet with the full hint and the count) and +1 `TrackRow` toggletip test.
  - Playwright: new `e2e/discover-ai-involvement.spec.ts`:
    - one row of five at 1280 and 1920;
    - two lines and no sideways scroll at 1000;
    - the 360 px sheet holds the select with its full hint, and choosing one filters the list;
    - axe clean on `/discover?classification=AiAssisted`, with the chip shown.

## P3 Help and records: `aba07ed` (Help) and the records commit

- Help and Manual:
  - `discover-browse` step 2 uses the prompt's text, with the keywords "fully ai", "ai-assisted" and "ai involvement";
  - `listener-ai-labels` gets the Discover tip;
  - listener tour step 1: "…Filter by genre, the AI that made it, vocals or AI involvement, and sort by…".
- **D37-C2:** the `discover-browse` summary and the Manual's lede name AI involvement too. `listener-ai-labels` step 1 now
  says the row summary starts with Fully AI or AI-assisted, because AI2 changed what it shows.
- Docs:
  - Decisions Log AI1–AI5, D37-C1 and D37-C2;
  - `frontend.md`: the five-control row and its height budget;
  - `ui-reference` §11: status line with the benchmark divergence;
  - this prompt copied to `overnight-prompt-ai-involvement-filter-2026-12-04.md`.

## Self-check

Clean build (`dotnet clean` then build, Release): 0 warnings, 0 errors. `dotnet format --verify-no-changes`: clean.

| Suite | Baseline | Final | Delta |
|---|---|---|---|
| Unit | 2051 | 2057 | +6 (validator theory) |
| Integration | 483 | 486 | +3 (filter tests) |
| Vitest | 1630 | 1636 | +6 |
| Playwright | 232 | 240 (239 + the same flake*) | +8 (4 tests × 2 colour projects) |
| `test:csp` | 14 | 14 | 0 |
| Lint | 0 / 7 | 0 / 7 | 0 |
| `tsc -b` | clean | clean | |

\* The final full run (sequential, nothing else running) failed the same `accessibility.spec.ts:232` test as the
baseline. Re-run alone on the branch, it passed in both colour projects (47 s for both). It takes about 25 s of its
30 s budget alone, so a long run tips it over. It is pre-existing and also flaked on `main`. Worth a `test.slow()` in
its own small change, out of scope here.

Not touched (§3):
- the label rule (AS1/PD54, `ProvenanceClassification`);
- detection results and the AI detection panel;
- the other filters' behaviour;
- the density and edge-alignment tests;
- the Discover lede and empty-state copy (UX8);
- `main`, pushes, PRs;
- `chore/extraction`, `c2508a9`, CD, dormant modules.

No new packages and no new endpoint.

## Verify locally

```bash
git checkout feat/ai-involvement-filter-2026-12-04
dotnet build SynthCrate.slnx -c Release && dotnet format SynthCrate.slnx --verify-no-changes
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~PublicTrackBrowse|FullyQualifiedName~PublicTrackRowPayload"
cd frontend && node node_modules/typescript/bin/tsc -b && node node_modules/eslint/bin/eslint.js . && node node_modules/vitest/vitest.mjs run
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/discover-ai-involvement.spec.ts e2e/public-page-breakpoints.spec.ts
# In the app (run skill): /discover, choose AI involvement → Fully AI; the URL gets ?classification=FullyAi
curl -s -o /dev/null -w '%{http_code}\n' "http://localhost:5078/api/v1/tracks?classification=Human"   # 422
```

## Observations

- "AI involvement" is also the name of the detector's percentage in Help ("What the AI involvement percentage means").
  The filter uses the creator's declaration, not the detector. Its hint says so, but the shared name could confuse.
  Phi may want to rename one of them.
- The Discover lede ("Filter by genre, by the AI that made it, or by its vocals") and the empty-filter body ("Try another
  genre, generator or vocals.") don't mention the new filter. They are UX8 placeholder copy, left for Marketing.

## D38 (2026-12-04 evening): rename and slow test, before the merge

Prompt: `docs/claude/overnight-prompt-merge-d37-2026-12-04.md`. Phi's form answers: PD61 (a), PD62 (a), PD63 (b), PD64 (a).

- **PD63: the filter is called "AI label".**
  - Changed: the select's label, the chip ("AI label: Fully AI") and its remove button, the API's 422 message ("Unknown
    AI label filter."), Help (`discover-browse` summary, step 2 and the keyword `"ai label"`; the `listener-ai-labels`
    tip), the Manual, listener tour step 1, `frontend.md`, `ui-reference` §11, the AllowAnonymous row's note, and the
    Vitest and Playwright names.
  - The e2e spec moved to `e2e/discover-ai-label.spec.ts`.
  - Unchanged: every detector string ("AI involvement" percentage, meter, panel, admin page, the two detector Help
    articles and keywords, `e2e/ai-detection.spec.ts`), `?classification=`, `aiClassification` and every identifier.
- **PD62:** the short desktop hint stays (D37-C1 confirmed).
- **PD64:** `test.slow()` on `accessibility.spec.ts`'s every-page axe test.
- The PR number and merge commit are in Code's report (`claude-shared\handoffs\code-report-merge-d37-2026-12-04.md`).
