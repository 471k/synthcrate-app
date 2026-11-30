# Run report: msw 3 lands (PR 27) and merged branches tidied (D12, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-msw3-pr27-2026-11-30.md` (Desktop's D12, from Phi's decision form sheet
`2026-11-30e`, submitted 12:04). Run by Claude Code on 2026-11-30, about 12:05–12:55 (Europe/Paris), autonomously,
first of three runs (then D9 private audio bucket, then D10 EF Core 10). Decisions recorded as Decisions Log rows
PD18 and PD19 in `architecture.md`.

**Result:** auto-delete of head branches is on; the six merged branches are deleted; **PR 27 (msw 3) is merged**
(`80e7a91`) on green required checks, and its branch was removed by the new setting.

## Checklist

- [x] 0.1 Live state matched: `main` = `origin/main` = `7f23bdf`; `origin/chore/msw-3-2026-11-29` = `8f170d8`; open PRs
      12, 13, 27, 28; PR 27 `CONFLICTING` (first read `UNKNOWN`, `CONFLICTING`/`DIRTY` a few seconds later); tree clean
- [x] P1 `delete_branch_on_merge` = `true` (confirmed by a second `gh api` read); six branches deleted
- [x] P2 `main` merged into the msw branch, lockfile regenerated, full frontend checks green, pushed, PR 27 merged
- [x] P3 Decisions Log PD18–PD19, prompt filed, this report, docs PR
- [x] Close: no closing keyword with a `#` number in any commit or PR body from this run

## P1. Auto-delete and the six merged branches (PD19)

`gh api -X PATCH repos/471k/synthcrate-app -F delete_branch_on_merge=true` returned `true`; a fresh read returned
`true`. Each branch passed `git merge-base --is-ancestor origin/<branch> origin/main`, then went in one
`git push origin --delete`:

| Branch | Tip | Merged |
|---|---|---|
| `fix/flaky-play-identity-test` | `7051109` | yes, deleted |
| `fix/wcag-label-in-name-2026-11-29` | `0612ef9` | yes, deleted |
| `chore/dependabot-ignore-stripe` | `3f7e421` | yes, deleted |
| `docs/github-followthrough-2026-11-30` | `fa18850` | yes, deleted |
| `chore/local-redis-port` | `ecad09f` | yes, deleted |
| `chore/run-skill` | `6f1688a` | yes, deleted |

No other branch was deleted. Local copies were left in place. The `archive` remote (a separate repository holding
`archive/chore/extraction` and the old PR refs) was not touched.

## P2. PR 27 (PD18)

- `git merge origin/main` on `chore/msw-3-2026-11-29`: conflicts only in `frontend/package.json` and
  `frontend/pnpm-lock.yaml`, as forecast. `PublicCreatorPage.test.tsx` auto-merged; no other conflict.
- `package.json`: `main`'s file, then `"msw": "^3.0.7"`. The diff against `main` is that one line.
- `pnpm-lock.yaml`: `main`'s file, then `corepack pnpm install` (no `--frozen-lockfile`): `msw 2.15.0 → 3.0.8`,
  +23 / −25 packages. The importer diff touches only the msw entry and vitest's peer suffix (which names msw); the
  rest is msw's own tree (`@mswjs/interceptors` 0.45.14, `@open-draft/until` 3, `cookie` 2, `cliui` 9 and its
  string-width/strip-ansi chain, `rettime` 0.11.13, …). `graphql` was already in the lockfile; it now appears as msw's
  optional peer. No other direct dependency changed.
- `git grep -n onUnhandledRequest frontend`: **1 hit, not a call site**: the doc comment in
  `src/test/__tests__/mswUnhandled.test.ts:6` that explains the msw 3 rename (D6 wrote it). Nothing to rename; the
  59 `onUnhandledFrame` uses are unchanged. Recorded as a deviation from "must be empty": renaming the word inside
  the comment would remove the explanation.
- Frontend checks on the merge (local, before pushing): `tsc -b` clean; ESLint 0 errors (7 warnings, the existing
  `react-hooks/incompatible-library` ones); **Vitest 1432 passed** (the branch had 1429; `main` added 3); the D6
  unmocked-request test 2/2; `pnpm build` OK (prerender wrote the four static pages); **Playwright 172 passed** on
  both projects (`PLAYWRIGHT_PORT=5098`, 8.5 minutes).
- Merge commit `0d169ab` (`Merge main into chore/msw-3-2026-11-29`), pushed normally.
- **CI first run: "Help stays in sync" failed** (a required check). The msw rename touches test files under gated
  feature folders, and the latest commit (the merge) carried no `[skip-help-sync]` marker. The workflow's documented
  override is that marker on the PR's tip commit, so I pushed an **empty commit** `5a49727`
  (`chore(test): mark the msw 3 merge as having no Help surface [skip-help-sync]`, with the one-line justification),
  rather than amending and force-pushing. Second run: all required checks green, `mergeStateStatus` `CLEAN`.
- `gh pr merge 27 --merge` at 12:48 → **`80e7a91`**. `git fetch --prune` showed
  `origin/chore/msw-3-2026-11-29` deleted by GitHub (the P1 setting works).
- **PR 28** (Dependabot msw 3.0.8) was still **open** right after the merge. Not touched; its state is checked again
  at the end of the three-run sequence (see the handoff).

**Help:** no Help change (test tooling). **Benchmark:** none.

## Required checks on PR 27 (second run, head `5a49727`)

Backend (build, format, test) 4m08s · Frontend (lint, typecheck, build, unit, e2e) 12m41s · Docker images 26s ·
Help stays in sync 4s · Non-negotiable-rules guardrails 8s · Analyze (csharp) 3m14s · Analyze (javascript-typescript)
1m23s: all pass.

## Deviations

1. `onUnhandledRequest` grep: one comment hit left in place (above).
2. The `[skip-help-sync]` empty commit on PR 27's branch, which the prompt didn't foresee; it is the workflow's own
   override and avoids a force-push.
3. The empty commit was made from a temporary worktree (`..\wt-msw27`, removed afterwards) so D9's work in progress
   stayed untouched; the gitleaks hook scans 0 bytes in a worktree, harmless for an empty commit.

## Known gaps / noticed, not fixed

- GitHub reports **3 open Dependabot alerts on `main`**, all transitive npm packages in `frontend/pnpm-lock.yaml`:
  `source-map-js` (high, GHSA-68fv-2mgg-jv7q), `browserslist` (high, GHSA-73wf-gq98-2v4g), `baseline-browser-mapping`
  (medium, GHSA-w5vr-8v7q-w6rv). They predate this run and aren't msw's. Not decided, so not touched.
- PR 28 open at the time of writing (above).

## Verify locally

```bash
gh api repos/471k/synthcrate-app --jq .delete_branch_on_merge          # true
git fetch --prune origin && git branch -r | grep -c "origin/"           # the six branches and the msw branch are gone
git log --oneline -1 80e7a91                                            # Merge pull request #27 …
git grep -n onUnhandledRequest frontend                                 # one comment line in mswUnhandled.test.ts
cd frontend && corepack pnpm install --frozen-lockfile && node node_modules/typescript/bin/tsc -b \
  && node node_modules/vitest/vitest.mjs run
```
