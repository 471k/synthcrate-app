# Overnight prompt: production service-worker check, then push and merge the two D24 branches (D25, 2026-12-02)

**Requester:** Phi · **Origin:** decision form sheet `2026-12-02c`, submission `72030liaoq1mso91cvr6`, 17:28: PD39 (push
both D24 branches, merge each on green, service worker first) and PD42 (run the production service-worker check before
merging P1). Facts from Code's D24 report (`claude-shared\handoffs\code-report-discover-polish-2026-12-02.md`, 17:18)
and live git read by Desktop at 17:21. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips
that phase and anything that depends on it: record why and continue with what doesn't.
**GitHub (README rule 10):** Phi's go-ahead (PD39) covers **these two branches only**: `fix/dev-service-worker` and
`feat/discover-polish`. One PR each, merged only on green required checks, merge commit (as for #39–#41). No direct push
to `main`, no force-push, no `--admin`. Never write a closing keyword followed by `#<number>` in a commit message or PR
body. PR bodies end with the attribution lines your session uses.
**Run order:** D25, then D26 (`desktop-prompt-discover-density-header-fold-2026-12-02.md`) in the same session.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                    # empty (repo was left on feat/discover-polish)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # 33fbd2b twice (--short takes one name per call)
git rev-parse --short fix/dev-service-worker          # 0a4e4aa (parent a32ec07, parent 33fbd2b)
git rev-parse --short feat/discover-polish            # f5713fc (7 commits on 33fbd2b, oldest 3a7e72b)
git ls-remote --heads origin fix/dev-service-worker feat/discover-polish   # nothing (never pushed)
gh pr list --state open --json number                 # []
```
A dirty tree gets `chore: checkpoint before merge-d24` (never a stash).

### 0.2 Notes for this run
`docs/claude/run-report-merge-d24-2026-12-02.md` is written as you go but **committed in D26** (first commit on D26's
branch), so this run adds no commits of its own to the two branches beyond the `main` merge in P3.

---

## P1. Production service-worker check (PD42) — on `fix/dev-service-worker`

`git checkout fix/dev-service-worker`, then in `frontend/`: `corepack pnpm install --frozen-lockfile`,
`pnpm build`, `pnpm preview --port 4173 --strictPort` (background).

Drive it with a throwaway Playwright script outside the repo (or under `frontend/e2e/tmp-` and deleted afterwards;
never committed), Chromium, `serviceWorkers: "allow"`:
1. Open `http://localhost:4173/`; `await page.evaluate(() => navigator.serviceWorker.ready)`; record the registration
   scope and `CACHE_NAME` seen in `caches.keys()` (expect `synthcrate-shell-v6`).
2. Listen with `context.on("request")` and note `request.serviceWorker()` (requests the worker itself sends to the
   network). Reload twice.
3. **Pass when:** on the second reload, no worker-sent network request for any `/assets/*` URL (served from the cache);
   at least one worker-sent request for `/fonts/dm-sans-400.woff2` (preloaded by `index.html`) and for `/manifest.json`
   (network-first); no `/api/` request goes through the worker.
4. `context.setOffline(true)`; navigate to `/discover`: the shell renders (from the cached `/`).
5. Stop the preview server.

**Fail** → don't merge P1 (skip P2), record exactly what was seen, continue with P3. Record the results either way in
the run report (URLs, `fromServiceWorker()` / `serviceWorker()` values).

---

## P2. Push and merge `fix/dev-service-worker` (PD39)

1. `git push -u origin fix/dev-service-worker`.
2. `gh pr create --base main --head fix/dev-service-worker --title "fix(app): service worker only in production, hashed assets cache-first"`
   Body: what (DP1, DP2 from the D24 run report), why (stale dev code in Phi's Chrome; un-hashed `public/` files cached
   forever in production), the P1 check result, tests (Vitest 1528, Playwright 190 on this branch), "No Help change".
3. `gh pr checks <n> --watch` (no `jq`). All required checks green → `gh pr merge <n> --merge`. Auto-delete removes the
   head branch (PD19).
   - `help-sync` red: the commits carry `[skip-help-sync]`; if the job still fails, push an empty commit
     `chore: skip help sync [skip-help-sync]` (the D12 fix) and wait again.
   - Any other red check: one fix attempt only if it is a flaky test known in earlier reports (rerun the job once);
     otherwise STOP P2, leave the PR open, record it.
4. `git checkout main && git pull --ff-only`; record the merge commit.

## P3. Update and merge `feat/discover-polish` (PD39)

1. `git checkout feat/discover-polish && git merge --no-ff origin/main -m "Merge main (D24 service worker) into feat/discover-polish"`
   (skip if P2 didn't merge; then the branch is already current with `main`). No conflicts are expected (Code's D24
   report: independent files). A conflict → resolve keeping both changes, record each file.
2. `corepack pnpm install --frozen-lockfile`; full local suite: build, unit, integration (Docker),
   `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`).
   Expected around unit 1992, integration 440, Vitest ≥ 1545 (+ the P1 tests if merged), Playwright 210 + 4 fixme.
   Red → STOP P3, record.
3. `git push -u origin feat/discover-polish`; `gh pr create --base main --title "feat(public): Discover polish and the shared track row"`.
   Body: P2–P6 summary from the D24 run report (row payload + `sort`, shared `TrackRow` on six surfaces, wide Discover,
   header nav, Help), the two kept-open fixme checks and that D26 addresses them (PD40, PD41), the Help surfaces
   changed, test counts.
4. Watch checks; merge on green with `--merge`. Same red-check rule as P2.
5. `git checkout main && git pull --ff-only`; record the merge commit. Post-merge CI on `main`: note its result
   (don't wait more than 20 minutes).

## P4. Records (for D26 to commit)
- Run report `docs/claude/run-report-merge-d24-2026-12-02.md`: live state, P1 results, PR numbers, merge commits,
  checks, any red and what was done, final `main`.
- Copy this prompt to `docs/claude/overnight-prompt-merge-d24-2026-12-02.md`.
- Don't write the handoff yet: D26 refreshes it once at the end of the session.
- If you won't run D26 now: commit both files on `docs/merge-d24-2026-12-02` locally, don't push, and refresh the
  handoff and write `claude-shared\handoffs\code-report-merge-d24-2026-12-02.md`.

## Do not touch
Everything outside the two branches; `main` directly; force-push; `chore/extraction`, commit `c2508a9`; CD; dormant
modules; the run skill's MySQL default (start.sh / SKILL.md, not part of this go-ahead); PD38 specs.

## Help
No Help change in this run (both branches carry their own Help: none for P1, D24's for Discover).
