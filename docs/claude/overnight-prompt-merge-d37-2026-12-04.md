# Prompt: rename the filter to "AI label", fix the slow axe test, merge D37 (D38, 2026-12-04)

**Requester:** Phi · **Origin:** form sheet `2026-12-04g`, submission `ljyi1xar2ve180wceszd`, 18:40: PD61 (a) push and
merge D37 on green, PD62 (a) keep the short desktop hint, PD63 (b) rename the filter to "AI label", PD64 (a) mark the
slow axe test slow in D37's PR. Facts from `code-instructions-desktop-2026-12-04d.md` and a `git grep` on the D37 branch
by Desktop at 18:41. · **Mode:** fully autonomous. Never stop to ask; a STOP ends that part: record why.
**GitHub:** the go-ahead covers **`feat/ai-involvement-filter-2026-12-04` only**: one PR, merged when the **7** required
checks pass, merge commit. No direct push to `main`, no force-push, no `--admin`, no empty commits, no closing keyword
followed by `#<number>`. If no checks appear within 10 minutes, close and reopen the PR once. Poll
`gh run list --commit <sha>`. PR body ends with your session's attribution lines.

## 0. Live-state check (STOP and report if a line differs)
```bash
git status --short                                                    # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main          # 49055e5 twice
git rev-parse --short feat/ai-involvement-filter-2026-12-04            # d0555fb (4 commits on 49055e5)
git ls-remote --heads origin feat/ai-involvement-filter-2026-12-04     # nothing
gh pr list --state open --json number                                 # []
git branch --merged main | grep chore/run-skill-pathconv-2026-12-04    # listed
```
Then `git branch -d chore/run-skill-pathconv-2026-12-04` (safe delete; if it refuses, record and continue) and
`git checkout feat/ai-involvement-filter-2026-12-04`.

## 1. Rename to "AI label" (PD63)
**Rule:** every user-facing string, accessible name and test that means **the filter** (the creator's declared
Fully AI / AI-assisted label) says **"AI label"**. Every string that means **the detector's percentage** keeps "AI
involvement" and is untouched: `AiDetectionPanel` ("75% AI involvement", meter "AI involvement 75 percent"),
`e2e/ai-detection.spec.ts`, the Help articles `listener-ai-detection-score` and `creator-ai-detection` (title and
keywords), and the manual's detector sections. Query parameter `classification`, the row field `aiClassification`, the
branch name and internal identifiers stay (record any identifier you rename).

Known filter occurrences (from `git grep -n -i "AI involvement"` on `d0555fb`; re-run it and cover any new ones):
- `frontend/src/features/public/components/DiscoverPage.tsx`: the select label and its chip (chip text becomes
  "AI label: Fully AI"; remove button "Remove filter AI label: …").
- `frontend/src/features/public/__tests__/DiscoverPage.test.tsx:314-369` (describe/it names and role names).
- `frontend/e2e/discover-ai-involvement.spec.ts`: `git mv` to `frontend/e2e/discover-ai-label.spec.ts`; names, the
  `FIVE` array, role names, comments.
- `frontend/e2e/public-page-breakpoints.spec.ts:77-94` (comments and `["AI label", "Sort"]`).
- `frontend/src/features/help/helpContent.ts`: `discover-browse` summary (`…or by AI label`), step 2 ("Use Genre, Made
  with, Vocals and AI label …"), keywords (replace `"ai involvement"` with `"ai label"`; keep `"fully ai"`,
  `"ai-assisted"`); `listener-ai-labels` tip → "On Discover, filter by \"AI label\" to see only Fully AI or AI-assisted
  tracks." Leave lines 391 and 456 (detector keywords) as they are.
- `frontend/public/user-manual/index.html:458, 464, 514`: the same three changes.
- `frontend/src/features/help/tours/listenerTour.ts:10`: "…vocals or AI label…".
- `docs/claude/frontend.md:322`, `docs/claude/ui-reference-2026-11-28.md:294-295`: "AI label".
The hint stays as built (PD62): desktop "From the creator's declaration."; phone sheet the full sentence.
Commit: `fix(public): call the Discover filter "AI label" (PD63)`.

## 2. Slow axe test (PD64)
In `frontend/e2e/accessibility.spec.ts`, the test "every SPA page renders the After Hours palette and passes axe"
(line ~232): add `test.slow();` as its first statement with a comment "PD64: axe on every SPA page takes ~25 s of the
30 s budget; slow() triples it." Nothing else changes. Commit: `test(e2e): give the every-page axe check more time (PD64)`.

## 3. Records
Decisions Log rows PD61, PD62 ("keep the short hint; confirms D37-C1"), PD63 ("filter renamed 'AI label'; the
detector keeps 'AI involvement'"), PD64; append "(renamed 'AI label', PD63)" to AI3's row and "confirmed by Phi (PD62)"
to D37-C1. Add a short "D38" section to `docs/claude/run-report-ai-involvement-filter-2026-12-04.md` (rename, slow
test; the PR number and merge commit go in the code report only). Copy this prompt to
`docs/claude/overnight-prompt-merge-d37-2026-12-04.md`. Commit (docs only, body `[skip-help-sync]`):
`docs(claude): record PD61-PD64`. §1's commit changes Help and carries it normally.

## 4. Suites, push, merge
Full suite (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright both projects, `pnpm test:csp`).
Expected near unit 2057, integration 486, Vitest 1636, Playwright 240, `test:csp` 14. The known flaky
`e2e/scroll-restoration.spec.ts`: rerun that spec once if it alone fails; anything else red → STOP.
Push, `gh pr create --base main --title "feat(public): AI label filter on Discover"`. Body: D37 summary
(`?classification=`, row label line, five-control row from `page-lg`, 11 rows kept), PD62–PD64, Help surfaces, tests.
Checks (7) → `gh pr merge <n> --merge`; `git checkout main && git pull --ff-only`; post-merge CI noted (allow 30 minutes).

## Do not touch
The detector's wording and panel; the label rule (AS1/PD54); the 11-row and edge-alignment tests (must pass
unchanged); Discover lede and empty-state copy (UX8); `chore/extraction`, `chore/codeql-and-local-redis`, `c2508a9`; CD.

## Close
`claude-shared\handoffs\code-report-merge-d37-2026-12-04.md` (rename list, slow test, PR number, merge commit, checks,
post-merge CI, branch deletion, README row verbatim), handoff refresh, log lines.
