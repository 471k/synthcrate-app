# Run report: push and merge the D26 branch (D27, 2026-12-02)

Prompt: `docs/claude/overnight-prompt-merge-d26-2026-12-02.md` (Desktop's D27; PD43, PD44). Run by Claude Code on
2026-12-02 from 20:50 (Europe/Paris), autonomously. GitHub go-ahead (PD43) for `fix/discover-density-header-fold` only.

**Status: done.** **#44** merged at 21:23 on the 7 required checks green, with a merge commit: **`90b565f`**.
`main` = `origin/main` = `90b565f`. GitHub's auto-delete removed the head branch. No open PRs.

## 0. Live state (20:50)

Every line matched the prompt:
- the tree was clean, on `fix/discover-density-header-fold`;
- `main` = `origin/main` = `dc502d3` after `git fetch --prune`;
- the branch was at `756547b` and includes `origin/main`;
- the branch was not on the remote;
- no open PRs.

Desktop's empty `.git/stale-maintenance-lock-desktop-2026-12-02` was there and was deleted. `origin/main` had not
moved, so no merge of `main` was needed.

## 1. Records (PD43, PD44)

`d7ad3be` `docs(claude): record PD43 and PD44`:
- Decisions Log rows PD43 and PD44;
- the D26 decision row on the 20rem threshold and the D26 run report now say "confirmed by Phi (PD44)";
- the prompt copied to `docs/claude/overnight-prompt-merge-d26-2026-12-02.md`.

No code change. No Help change (records only).

## 2. Suite (local, Windows, branch at `d7ad3be`)

| Check | Result |
|---|---|
| Build (Release) | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 1992 passed |
| Integration (Docker) | 440 passed |
| `pnpm install --frozen-lockfile` | up to date |
| `tsc -b` | clean |
| Lint | 0 errors (7 existing warnings) |
| Vitest | 1574 passed |
| Playwright, both projects (`PLAYWRIGHT_PORT=5098`) | 220 passed, 0 skipped (11.4 min) |

Every count matched the prompt's expectation.

## 3. Push and merge

- Pushed at 21:08. PR **#44** "fix(public): Discover row density and a public header fold", opened 21:08.
- The body covers PD40, PD41 + PD44, the two former `fixme` checks, the Help steps (`listener-charts`, `sign-up-creator`, manual), the D24/D25 records it carries, and the test counts. It has no closing keyword.
- Checks (all passed, first run, no rerun):

| Check | Time |
|---|---|
| Backend — build, format, test | 5m5s |
| Frontend — lint, typecheck, build, unit test, e2e | 14m34s |
| Docker images build (no push) | 1m15s |
| Help stays in sync (CLAUDE.md rule 7) | 5s |
| Non-negotiable-rules guardrails | 11s |
| Analyze (csharp) | 3m48s |
| Analyze (javascript-typescript) | 1m15s |
| CodeQL (summary, not required) | 4s |

- `gh pr merge 44 --merge` at 21:23, giving `90b565f`. No `--admin`, no force-push, no empty commit.
- Local `main` fast-forwarded to `90b565f`.

## 4. Post-merge CI on `90b565f`

CI and CodeQL both green (checked 21:34, within the 20-minute wait).

## Deviations

None.

## Help

No Help change in this run (records only). #44 itself carries the D26 Help changes.

## Open, carried unchanged

- global `Label` `leading-5`;
- `@radix-ui/react-popover` (not added);
- PD38 / AI-only store specs (not run);
- `start.sh` / `SKILL.md` MySQL default 3307 vs `.env` 13306.

This report is committed on `docs/merge-d26-2026-12-02` from the new `main`, locally, **not pushed** (it goes with the
next go-ahead).

## Local verify

```bash
git fetch --prune origin
git rev-parse --short origin/main            # 90b565f
gh pr view 44 --json state,mergeCommit       # MERGED, 90b565f7…
gh run list --commit 90b565f7854182881e81bbc77c24d5566d17edc5
git log --oneline -1 docs/merge-d26-2026-12-02
```
