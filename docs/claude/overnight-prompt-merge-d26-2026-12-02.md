# Prompt: push and merge the D26 branch (D27, 2026-12-02)

**Requester:** Phi · **Origin:** decision form sheet `2026-12-02e`, submission `jkl8md393oyq8o3nlih1`, 20:47: PD43
(push `fix/discover-density-header-fold`, one PR, merge on green) and PD44 (keep the 20rem public-header fold
threshold). Facts from Code's D25 + D26 report (`claude-shared\handoffs\code-report-discover-density-header-fold-2026-12-02.md`)
and local refs read by Desktop at 20:47 (read-only; no fetch). · **Mode:** fully autonomous, no user present. Never
stop to ask. A STOP ends the run: record why.
**GitHub (README rule 10):** the go-ahead (PD43) covers **this branch only**. One PR, merged only when the **7**
required checks are green (the "CodeQL" summary check isn't required), merge commit, as #42 and #43. No direct push to
`main`, no force-push, no `--admin`, no empty commits to get a check green. Never write a closing keyword followed by
`#<number>` in a commit message or PR body. The PR body ends with your session's attribution lines.

---

## 0. Live-state check (STOP and report if any line differs)
```bash
git status --short                                         # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # dc502d3 twice
git rev-parse --short fix/discover-density-header-fold     # 756547b
git merge-base --is-ancestor origin/main fix/discover-density-header-fold && echo includes-main   # includes-main
git ls-remote --heads origin fix/discover-density-header-fold   # nothing (never pushed)
gh pr list --state open --json number                      # []
```
If `.git/stale-maintenance-lock-desktop-2026-12-02` exists (an empty file Desktop left on 2026-12-02), delete it.
If `origin/main` has moved past `dc502d3`: merge it into the branch, rerun the full suite (below), and record it.

## 1. Records (PD43, PD44)
On the branch, one commit `docs(claude): record PD43 and PD44`:
- Decisions Log rows: PD43 (GitHub go-ahead for this branch; Phi, form, 2026-12-02 20:47) and PD44 ("Keep 20rem:
  confirms Claude Code's D26 deviation; 320 px phones at normal text stay inline, large text and real overflow fold";
  Phi, form, 2026-12-02 20:47). Where the D26 decision row or the run report says the threshold waits for Phi, add
  "confirmed by Phi (PD44)".
- Copy this prompt to `docs/claude/overnight-prompt-merge-d26-2026-12-02.md`.
No code change. No Help change (records only).

## 2. Suite
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `corepack pnpm install --frozen-lockfile`,
`tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`). Expected: unit 1992, integration 440,
Vitest 1574, Playwright 220 with 0 skipped. Red → STOP, don't push.

## 3. Push and merge
1. `git push -u origin fix/discover-density-header-fold`.
2. `gh pr create --base main --head fix/discover-density-header-fold --title "fix(public): Discover row density and a public header fold"`.
   Body: PD40 (11 rows at 1280×900: count in the column-header row, compact top padding; hint, labels, 56 px rows and
   44 px targets unchanged), PD41 + PD44 (signed-out public header folds Charts, Sign in, Sign up and For creators into
   "Menu" below 20rem or on overflow; signed in never folds), the two former fixme checks now real, Help changes
   (`listener-charts`, `sign-up-creator`, manual), the D24/D25 records it carries, test counts.
3. `gh pr checks <n> --watch` (no `jq`; GitHub Actions was slow this evening, so allow up to 60 minutes before calling
   it stuck). All 7 required checks green → `gh pr merge <n> --merge`. Auto-delete removes the head branch.
   A red check: rerun the job once only if it is a known flaky test from earlier reports; otherwise STOP, leave the PR
   open, record it.
4. `git checkout main && git pull --ff-only`. Note post-merge CI and CodeQL on the merge commit (wait at most 20
   minutes).

## 4. Close
- Run report `docs/claude/run-report-merge-d26-2026-12-02.md` (PR number, merge commit, checks, post-merge CI). It
  can't ride in the PR it records: commit it on `docs/merge-d26-2026-12-02` from the new `main`, locally, **don't
  push** (it goes with the next go-ahead).
- `claude-shared\handoffs\code-report-merge-d26-2026-12-02.md` with its README row verbatim; refresh
  `handoff-2026-11-30.md`; `log.md` lines.
- Carry open, unchanged: global `Label` `leading-5`; `@radix-ui/react-popover` (not added); PD38 / AI-only store
  specs (not run); `start.sh` / `SKILL.md` MySQL default 3307 vs `.env` 13306.

## Do not touch
Everything outside this branch and the records branch; `main` directly; force-push; `chore/extraction`, commit
`c2508a9`; CD; dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing); the run skill's
MySQL default; PD38 specs.
