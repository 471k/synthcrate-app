# Overnight master prompt: land msw 3 (PR 27) and tidy merged branches (D12, 2026-11-30)

**Requester:** Phi · **Origin:** decision form sheet `2026-11-30e`, submitted 12:04: PD18 (PR 27 route) and PD19
(auto-delete head branches), recorded in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`. Background:
`docs/claude/run-report-github-followthrough-2026-11-30.md` P3 (why PR 27 stopped). · **Mode:** fully autonomous, no
user present. Never stop to ask. A STOP skips that phase and what depends on it; record why and continue.
**Run order:** first of three, then `desktop-prompt-private-audio-bucket-2026-11-30.md` (D9), then
`desktop-prompt-microting-ef10-2026-11-30.md` (D10) (`desktop-note-for-code-run-order-2026-11-30.md`).

**GitHub actions this run may take (PD18, PD19), and no others:** switch on the repository setting "Automatically
delete head branches"; delete the six merged branches listed in P1; push `chore/msw-3-2026-11-29` normally; merge PR 27
on green required checks; plus the closing docs PR. Don't touch PRs 12, 13 or 28. No direct push to `main`, no
force-push, no `--admin`. Never write a closing keyword followed by `#<number>` in a commit message or PR body.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main        # 7f23bdf 7f23bdf
git rev-parse --short origin/chore/msw-3-2026-11-29                  # 8f170d8 (PR 27's head)
gh pr list --state open --json number                                # 12, 13, 27, 28
gh pr view 27 --json mergeable,headRefOid                            # CONFLICTING, 8f170d8…
git status --short                                                   # empty
```

### 0.2 Run report
`docs/claude/run-report-msw3-pr27-2026-11-30.md`: checklist P1–P3 + Close.

---

## 1. Decisions
| ID | Decision (Phi, 2026-11-30 12:04) | Phase |
|---|---|---|
| PD18 | Update PR 27's branch from `main`, regenerate the lockfile, full frontend checks, normal push, merge on green; PR 28 closes by itself | P2 |
| PD19 | Turn on auto-delete of head branches; delete the six merged branches now | P1 |
Record both as Decisions Log rows in the closing docs PR, "Phi (decision form, 2026-11-30 12:04)".

## 2. Do not touch
| What | Why |
|---|---|
| PRs 12, 13 (PD7, superseded by D10 later), 28 (Dependabot closes it after PR 27) | Not this run's. If PR 28 is still open an hour after P2, record it; don't close it. |
| Any branch other than the six in P1 and `chore/msw-3-2026-11-29` | Only those are decided. |
| `main` directly, force-push, `chore/extraction`, `c2508a9`, CD, dormant modules, secrets | Standing rules. |
| Packages other than `msw` (and what pnpm resolves for it) | If `pnpm install` wants to change another direct dependency, STOP P2. |

## 3. Constraints (restated)
TypeScript strict, no `any`; RTK Query, no `useEffect` for data fetching; no assertion loosened; no backend change.
Never log PII; no secrets. Tests after each phase; never push red.

---

## P1. Auto-delete setting and the six merged branches (PD19)
1. `gh api -X PATCH repos/471k/synthcrate-app -F delete_branch_on_merge=true`, then confirm with
   `gh api repos/471k/synthcrate-app --jq .delete_branch_on_merge` → `true`. Done first, so PR 27's branch is removed
   automatically when it merges.
2. For each of `fix/flaky-play-identity-test`, `fix/wcag-label-in-name-2026-11-29`, `chore/dependabot-ignore-stripe`,
   `docs/github-followthrough-2026-11-30`, `chore/local-redis-port`, `chore/run-skill`:
   `git merge-base --is-ancestor origin/<branch> origin/main` must succeed (merged); then
   `git push origin --delete <branch>`. A branch that isn't merged or doesn't exist: skip it, record it.
3. Local copies of those branches: leave them (Phi's local repo; not decided).
**Help:** no Help change. **Benchmark:** GitHub's own recommendation; PRs keep the history and a deleted branch can be
restored from its PR.

## P2. Update PR 27's branch and merge it (PD18)
```bash
git checkout chore/msw-3-2026-11-29 && git pull --ff-only origin chore/msw-3-2026-11-29
git merge origin/main      # a normal merge commit; never rebase (the branch is already on GitHub)
```
Expected conflicts: `frontend/package.json` and `frontend/pnpm-lock.yaml` (Dependabot bumps merged after the branch was
cut; the msw line sits next to the jsdom line).
- `package.json`: take `main`'s version of the file, then set `"msw": "^3.0.7"` (the branch's spec). Nothing else.
- `pnpm-lock.yaml`: take `main`'s version, then `cd frontend && corepack pnpm install` (no `--frozen-lockfile`) to
  regenerate it. Its diff against `main`'s lockfile must touch only msw and msw's own dependencies.
- A conflict in the three shared test files (`UserMenu.test.tsx`, `ConnectionRow.test.tsx`, `PublicCreatorPage.test.tsx`):
  keep both sides (WCAG's accessible names from `main`, msw's `onUnhandledFrame`). Any other conflict: `git merge --abort`,
  STOP P2, report.
- **New `setupServer` users since the branch was cut:** tests added on `main` after `a696816` may still call
  `listen({ onUnhandledRequest: … })`. After the merge, `git grep -n onUnhandledRequest frontend` must be empty; rename
  any hit to `onUnhandledFrame`, keeping the value. Record the count.
Then the full frontend checks: `tsc -b`, lint (0 errors), Vitest (≥ the branch's 1429 plus any tests `main` added), the
unmocked-request test from D6 still passing, `pnpm build`, Playwright both projects (`PLAYWRIGHT_PORT=5098`). Red: don't
push; STOP; report.
Commit the merge (message: `Merge main into chore/msw-3-2026-11-29`), push normally (`git push origin
chore/msw-3-2026-11-29`), wait for PR 27's required checks (`gh pr checks 27 --watch`, 30 minutes), then
`gh pr merge 27 --merge`. `git checkout main && git pull --ff-only`. Confirm the branch was auto-deleted (P1).
After an hour (or at the end of the three-run sequence, whichever is first): record PR 28's state.
**Help:** no Help change (test tooling). **Benchmark:** none.

## P3. Records
Branch `docs/msw3-pr27-2026-11-30` from the new `main`: Decisions Log rows PD18 and PD19 (PD20 and PD21 are recorded by
D9 and D10); this prompt copied to `docs/claude/overnight-prompt-msw3-pr27-2026-11-30.md`; the run report. Commit
`docs(decisions): record PD18-PD19 and the msw 3 run report`; PR; merge on green.

## 4. Close
- [ ] `delete_branch_on_merge` is `true`; the six branches deleted (or skipped with a reason); no other branch deleted.
- [ ] PR 27 merged; `git grep -n onUnhandledRequest frontend` empty on `main`; full frontend checks green on `main`.
- [ ] PRs 12, 13 untouched; PR 28's state recorded.
- [ ] No closing keyword with a `#` number in any commit or PR body from this run.
- [ ] Don't refresh the handoff yet: D9 and D10 run next. Append a `claude-shared\log.md` line (real time) and continue
      with D9.
