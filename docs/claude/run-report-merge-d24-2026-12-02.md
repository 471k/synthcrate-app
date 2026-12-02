# Run report: production service-worker check, then push and merge the two D24 branches (D25, 2026-12-02)

Prompt: `docs/claude/overnight-prompt-merge-d24-2026-12-02.md` (Desktop's D25; PD39, PD42). Run by Claude Code on
2026-12-02 from 17:35 (Europe/Paris), autonomously, followed by D26 in the same session. GitHub go-ahead (PD39) for
`fix/dev-service-worker` and `feat/discover-polish` only.

**Status at the time of this commit:** P1 passed. P2: PR #42 is open, but **GitHub Actions has been in an outage since
about 17:45** ("Incident with Webhooks and Actions", Actions `major_outage`), so no check has run and nothing has merged.
P3's merge was verified locally in advance (below). D26 started on its fallback base meanwhile. A follow-up commit
records the merges once Actions is back.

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

## P2. Push and merge `fix/dev-service-worker`: waiting on GitHub Actions

- 17:42 pushed. **PR #42** opened: "fix(app): service worker only in production, hashed assets cache-first", with the P1
  results in the body.
- No workflow run started: `gh run list --branch fix/dev-service-worker` stayed empty and `gh pr checks 42` reported "no
  checks".
- githubstatus.com: Webhooks `degraded_performance` and Actions `partial_outage` at 17:50, then `major_outage` from
  about 18:00 ("Incident with Webhooks and Actions", investigating).
- The PR is `MERGEABLE` but `BLOCKED` (its required checks never reported).
- Not done: no merge without green checks, no `--admin`, no empty commit (that remedy is only for the help-sync check,
  which hasn't run either).

## P3. `feat/discover-polish`: merge verified locally, waiting for P2

P3 can't start until #42 merges. Meanwhile, the merge was rehearsed on a local throwaway branch `tmp/d25-verify`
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

## Records

This report and the prompt copy are committed as the first commit of D26's branch, as the prompt asks.
