# Prompt: fix the creator-view line, merge the label + detection block (D40, 2026-12-04)

**Requester:** Phi · **Origin:** form sheet `2026-12-04m`, submission `1qoeapi09hxux7ze37d3`, 22:30: PD70 (a) fix the
creator-view line in D39's PR; PD69 (a) push and merge D39 on green. Facts from `code-instructions-desktop-2026-12-04f.md`
and the D39 branch read by Desktop at 22:31. · **Mode:** fully autonomous. Never stop to ask; a STOP ends that part.
**GitHub:** the go-ahead covers **`feat/label-detection-2026-12-04` only**: one PR, merged when the **7** required checks
pass, merge commit. No direct push to `main`, no force-push, no `--admin`, no empty commits, no closing keyword followed
by `#<number>`. No checks within 10 minutes → close and reopen the PR once. Poll `gh run list --commit <full sha>`.
PR body ends with your session's attribution lines.
**Test rule (PD65):** a test outside the change that fails once → rerun the affected suites in full once; push only if
that run is entirely green; record both failures and add them to the watch list. `e2e/scroll-restoration.spec.ts` may be
rerun alone once. Local Playwright with `PLAYWRIGHT_PORT=5180` (another project's Vite may hold 5173).

## 0. Live-state check (STOP and report if a line differs)
```bash
git status --short                                             # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # 0be6453 twice
git rev-parse --short feat/label-detection-2026-12-04          # 21e98d6 (4 commits on 0be6453)
git ls-remote --heads origin feat/label-detection-2026-12-04   # nothing
gh pr list --state open --json number                          # []
git checkout feat/label-detection-2026-12-04
```

## 1. Creator-view line (PD70, LD-C4)
Facts on `21e98d6`: `CreatorAiDetectionResponse(PublicAiDetectionResponse Public, bool HiddenByAdmin, …)`
(`Contracts/Responses/AiDetectionResponses.cs:22-32`), built in `GetCreatorAiDetectionHandler`
(`Application/AiDetection/AiDetectionQueries.cs:66-94`); the view prints "This score is public on your track page."
(`features/tracks/components/CreatorAiDetectionPanel.tsx:127`; test `AiDetectionPanels.test.tsx:137`).
1. Check whether `Public` in the creator response already carries D39's states (`UnderReview` / `Reviewed`), i.e. the
   handler builds it through the same PD67 rule as the public read.
   - **Yes** → no backend change.
   - **No** → make the handler build `Public` with the same rule (reuse, don't duplicate it), so the creator's `Public`
     equals what listeners get. The creator's raw figures (`ProbabilityAi`, `Confidence`, …) stay as they are.
2. View, replacing the line at `:127` by state:
   - `UnderReview` → "Listeners see \"Detection under review.\" while an admin checks this scan."
   - `Reviewed` → "Listeners see \"Reviewed: the creator's declaration stands.\""
   - `Hidden` → keep today's hidden-by-admin wording (unchanged).
   - otherwise → "This score is public on your track page." (unchanged).
3. Tests: Vitest for each state's line; integration: the creator response's `Public.State` is `UnderReview` with an open
   `AiScanScoresHuman` flag and `Reviewed` after it's resolved (same as the public read), and the raw figures are still
   present for the owner; another creator still gets 404 on that read (existing test stays green).
4. Help: `creator-ai-detection`'s tip (added in D39) already says what listeners see during a review; make it match the
   view's two sentences if it differs; manual to match. Decisions Log: PD69, PD70 ("fixes LD-C4"), and append "fixed by
   PD70" to LD-C4. Commit: `fix(ai-detection): the creator view says what listeners see during a review (PD70)`.

## 2. Suites, push, merge
Full suite (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright both projects, `pnpm test:csp`).
Expected near unit 2067+, integration 489+, Vitest 1645+, Playwright 240, `test:csp` 14, lint 0/7. Apply PD65.
Add a short "D40" section to `docs/claude/run-report-label-detection-2026-12-04.md` (PD70; the PR number and merge
commit go in the code report) and copy this prompt to `docs/claude/overnight-prompt-merge-d39-2026-12-04.md` (commit
`docs(claude): record PD69 and PD70`, body `[skip-help-sync]` if that commit touches no Help file).
Push, `gh pr create --base main --title "feat(tracks): declared label and detection in one block"`. Body: LD1/LD2, PD67
states (never "Human-made" publicly), PD68 (track page only), PD70, Help surfaces, tests. Checks (7) →
`gh pr merge <n> --merge`; `git checkout main && git pull --ff-only`; post-merge CI noted (allow 30 minutes).

## Do not touch
Detection scoring, thresholds, flag rules; moderation actions; the label rule; the AI label filter; Discover's layout and
density tests; `chore/extraction`, `chore/codeql-and-local-redis`, `c2508a9`; CD.

## Close
`claude-shared\handoffs\code-report-merge-d39-2026-12-04.md` (PD70 path taken: backend change or not; PR number, merge
commit, checks, post-merge CI; README row verbatim), handoff refresh, log lines.
