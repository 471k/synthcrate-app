# Run report: merge provenance v2 and the email preview links (D34, 2026-12-04)

Prompt: `docs/claude/overnight-prompt-merge-d31-d32-2026-12-04.md` (Desktop's D34; PD51–PD57). Run by Claude Code on
2026-12-04 from about 01:00 (Europe/Paris), autonomously. GitHub go-ahead (PD51, PD52, PD56) covers
`feat/provenance-v2-2026-12-03` and `feat/email-preview-link-2026-12-03` in this repo, and deleting the merged
consultation branch.

This report covers §0, part 1, and part 2 up to its records commit. The D32 PR and its merge are recorded in the code
report (`claude-shared\handoffs\code-report-merge-d31-d32-2026-12-04.md`) and the handoff, so no further docs PR is
needed.

## 0. Live state (about 01:00)

Every line matched the prompt:
- the app tree was clean;
- `main` = `origin/main` = `de4558d` after `git fetch --prune`;
- `feat/provenance-v2-2026-12-03` was at `eb22ce9`, 8 commits on `de4558d`;
- `feat/email-preview-link-2026-12-03` was at `8676f25`, 6 commits on `de4558d`;
- neither branch was on the remote;
- there were no open PRs;
- in the consultation repo, `main` = `origin/main` = `68c6321`, and the only untracked file was `AGENTS.md`.

## 1. D31: provenance v2 (PD51, PD54, PD55)

**Records.** `4018a65` `docs(claude): record PD51, PD53-PD55`:
- Decisions Log rows PD51, PD53, PD54 and PD55;
- PV4's row and the D31 run report's open decision 1 now say "confirmed by Phi (PD54)".

**Suite (local, Windows, branch at `4018a65`).** Every check passed on the first run, with no rerun.

| Check | Result |
|---|---|
| Build (Release) | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2028 passed |
| Integration (native MySQL) | 459 passed |
| `tsc -b` | clean |
| Lint | 0 errors (the 7 existing warnings) |
| Vitest | 1616 passed (157 files) |
| Playwright, both projects (`PLAYWRIGHT_PORT=5098`) | 232 passed, none flaky (10.6 min) |
| `pnpm test:csp` | 13 passed |

`scroll-restoration.spec.ts` passed this time.

**PR.**
- **#49** "feat(provenance): per-part AI declaration and the Fully AI / AI-assisted label" was opened at 01:20.
- The body covers the parts, plan and channel, the PD38 gate, the AS1 label with PD54, the derived v1 fields, the
  backfill migration, the DDEX spec and Help. It flags that **the save request changes shape**, with the frontend
  and the API in the one PR, and gives the tests.
- It has no closing keyword.

**Checks.** All seven required checks passed on the first run:

| Check | Time |
|---|---|
| Backend — build, format, test | 5m9s |
| Frontend — lint, typecheck, build, unit test, e2e | 11m41s |
| Docker images build (no push) | 2m5s |
| Help stays in sync (CLAUDE.md rule 7) | 10s |
| Non-negotiable-rules guardrails | 7s |
| Analyze (csharp) | 4m45s |
| Analyze (javascript-typescript) | 1m21s |
| CodeQL (summary, not required) | 3s |

**Merge.**
- `gh pr merge 49 --merge` ran at 01:32 and gave **`eaaaa34`**. There was no `--admin`, no force-push and no empty
  commit.
- Local `main` fast-forwarded to `eaaaa34`.
- GitHub's auto-delete removed the head branch.

**Post-merge CI on `eaaaa34`:** CodeQL passed (01:37) and CI passed (01:49), both within the 20-minute wait.

## 2. D32: email preview links (PD52, PD53), up to the records commit

**Merge of `main`.** `ec54f91` "Merge main (D31 provenance v2) into feat/email-preview-link-2026-12-03".
- The one conflict was the expected one, in the `docs/claude/architecture.md` Decisions Log, and both sides only
  appended rows.
- Resolution: both sides were kept and nothing was dropped.
  - Main's order was kept: D31's 2026-12-03 rows, then the 2026-12-04 PD rows.
  - D32's twelve 2026-12-03 rows (PD49, EP1–EP6, D32-C1–C5) went between D31-C6 and PD51, so every row is in date
    order.
- Check: the merged file differs from `main` by D32's own changes only, which are the Feature Module Map line, the
  AllowAnonymous row, the PD48 edit and the twelve rows.
- `frontend/e2e-csp/enforced.spec.ts`, which both branches touched, merged automatically.
- Nothing else conflicted.

**Records.** This commit, `docs(claude): record PD52 and the D34 merges`:
- Decisions Log row PD52;
- D32-C2's row and the D32 run report now say "confirmed by Phi (PD53)";
- this report;
- the prompt copy.

No code change. No Help change: both branches carry their own Help.

**Suite (local, Windows).** It ran on the merge `ec54f91`, with only these records uncommitted, which are docs only.
`corepack pnpm install --frozen-lockfile` found the lockfile up to date. Every check passed on the first run, with no
rerun.

| Check | Result |
|---|---|
| Build (Release) | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2051 passed (D31's 2028 + D32's 23) |
| Integration (native MySQL) | 483 passed (459 + 24) |
| `tsc -b` | clean |
| Lint | 0 errors (the 7 existing warnings) |
| Vitest | 1630 passed (159 files; 1616 + 14) |
| Playwright, both projects (`PLAYWRIGHT_PORT=5098`) | 232 passed, none flaky (10.6 min) |
| `pnpm test:csp` | **14** passed |

## 3. Consultation repo (PD56, PD57)

- `git push origin --delete docs/todo-ai-store-backlog-2026-12-03`: deleted on the remote. #10 had merged it at
  `68c6321`.
- `git branch -d docs/todo-ai-store-backlog-2026-12-03` deleted it locally (it was at `4bba9f3`, merged).
- The untracked `AGENTS.md`, never committed, was removed. `git status --short` is now empty.
- `docs/todo-2026-11-29` and everything else were left untouched.

## Deviations

None.

## Do not touch: checked

- D31 and D32 content: only the records commits and the merge resolution changed.
- `chore/extraction` and `c2508a9`: untouched.
- No CD, no dormant module.
- The production CSP disposition is still report-only.
