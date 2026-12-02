# Run report: production service-worker check, then push and merge the two D24 branches (D25, 2026-12-02)

Prompt: `docs/claude/overnight-prompt-merge-d24-2026-12-02.md` (Desktop's D25; PD39, PD42). Run by Claude Code on
2026-12-02 from 17:35 (Europe/Paris), autonomously, followed by D26 in the same session. GitHub go-ahead (PD39) for
`fix/dev-service-worker` and `feat/discover-polish` only.

**Status: done.** P1 passed. Both branches merged, each on green required checks, with merge commits:
- **#42** at 18:49, `274ac23`;
- **#43** at 19:30, `dc502d3`.

`main` = `origin/main` = `dc502d3`.

GitHub had an Actions outage ("Incident with Webhooks and Actions") through the run, so each PR's checks started late. Nothing was forced. (This section and P2/P3 were updated by a follow-up commit on D26's branch.)

## 0.1 Live state (17:35)

Every line matched the prompt:
- the tree was clean, on `feat/discover-polish`;
- `main` = `origin/main` = `33fbd2b`;
- `fix/dev-service-worker` = `0a4e4aa` (parents `a32ec07`, then `33fbd2b`);
- `feat/discover-polish` = `f5713fc` (7 commits on `33fbd2b`, the oldest `3a7e72b`);
- neither branch was on the remote;
- no open PRs.

## P1. Production service-worker check (PD42): passed

`fix/dev-service-worker`, `pnpm build`, `pnpm preview --port 4173 --strictPort`. A throwaway Node script
(`@playwright/test`'s Chromium, `serviceWorkers: "allow"`) was run from `frontend/e2e/` and deleted afterwards, never
committed.

| Check | Seen | Result |
|---|---|---|
| Registration | `navigator.serviceWorker.ready` scope `http://localhost:4173/`; controlled on both reloads | pass |
| Cache | `caches.keys()` = `["synthcrate-shell-v6"]`, holding `/`, `/manifest.json`, the two `/assets/index-*.{js,css}` and the four fonts | pass |
| `/assets/*` on the second reload | page responses `/assets/index-CAQzMqLl.css` and `/assets/index-5U-vfINL.js` have `fromServiceWorker() = true`; the worker sent no `/assets/` request (`request.serviceWorker()` set on none) | pass |
| Network-first files | worker-sent requests on the second reload: `/`, `/fonts/dm-sans-400.woff2`, `/fonts/bodoni-moda-700.woff2`, `/fonts/dm-sans-500.woff2`, `/fonts/dm-sans-600.woff2` | pass |
| `/manifest.json` | Chromium never requested it on a reload (only the worker's install precache did); see below | pass (adapted) |
| `/api/` | no worker-sent `/api/` request in any phase | pass |
| Offline `/discover` | `context.setOffline(true)`: title "Discover — SynthCrate", the header (Discover, Charts, Sign in, Sign up, For creators) and the h1 "Discover" rendered; `/discover`, the assets and the fonts all `fromServiceWorker() = true`, 200 | pass |

**Adaptation (manifest):** the page fetches the manifest only on demand, not on load, so a plain reload can't show the
network-first rule for it. A page `fetch("/manifest.json")` showed it instead:
- the worker sent its own network request (`request.serviceWorker()` set);
- the page's response was `fromServiceWorker() = true`, status 200.

The preview server was stopped afterwards.

## P2. Push and merge `fix/dev-service-worker`: merged (#42)

- 17:42 pushed. **PR #42** opened: "fix(app): service worker only in production, hashed assets cache-first", with the P1
  results in the body.
- No workflow run started: `gh run list --branch fix/dev-service-worker` stayed empty and `gh pr checks 42` reported "no
  checks".
- githubstatus.com: Webhooks `degraded_performance` and Actions `partial_outage` at 17:50, then `major_outage` from
  about 18:00 ("Incident with Webhooks and Actions", investigating).
- The PR is `MERGEABLE` but `BLOCKED` (its required checks never reported).
- No `--admin` and no empty commit. The PR was left alone until the webhook arrived late and the checks ran.
- **All 7 required checks passed:**
  - Backend;
  - Frontend;
  - Docker;
  - Help sync;
  - guardrails;
  - CodeQL `Analyze (csharp)` and `Analyze (javascript-typescript)`.
- The separate "CodeQL" summary check stayed pending (the outage). It is **not** a required check: branch protection lists seven, and the PR showed `UNSTABLE`, not `BLOCKED`.
- **Merged 18:49 with `gh pr merge 42 --merge`**: merge commit `274ac23`, and the remote branch was auto-deleted.

## P3. `feat/discover-polish`: merged (#43)

While #42 waited, the merge was rehearsed on a local throwaway branch `tmp/d25-verify`
(`feat/discover-polish` + `--no-ff fix/dev-service-worker`). Its tree equals what merging `origin/main` will give after
#42.

**One conflict, which the D24 report didn't foresee:** `frontend/e2e/public-page-breakpoints.spec.ts`, because both
branches appended tests at its end. Resolved by keeping both (D24's public-header checks, then P1's "no service worker on
the dev server" test). `rerere` recorded the resolution.

Full local suite on that tree (`4c43c4b`), all green:

| Check | Result |
|---|---|
| Build | 0 warnings |
| Unit | 1992 |
| Integration | 440 |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors (7 existing warnings) |
| Vitest | 1566 (152 files) |
| Playwright (both projects) | **212 passed, 4 skipped** (D24's two `fixme` checks × 2) |

**The real merge:** `git merge --no-ff origin/main` on `feat/discover-polish` gave `dd8f700`.
- `rerere` replayed the resolution, and the staged tree was **`4c43c4b`, identical to the rehearsal tree**, so the suites above stand for it and weren't re-run.
- Pushed at 18:50, then **PR #43** "feat(public): Discover polish and the shared track row". The body has the P2–P6 summary, the two `fixme` gaps that D26 addresses (PD40, PD41), Help and the test counts.
- All 7 required checks passed, again after a late start.
- **Merged 19:30 with `gh pr merge 43 --merge`**: merge commit `dc502d3`.
- `tmp/d25-verify` was deleted locally.

**Post-merge CI on `main`:** `274ac23` (#42): CI and CodeQL green. `dc502d3` (#43): no run had started by 19:50, the end of the 20-minute wait (the Actions outage delayed every webhook this run). Its PR checks were green on the same tree; the next session checks `gh run list --branch main`.

## Records

This report and the prompt copy are committed as the first commit of D26's branch, as the prompt asks.
