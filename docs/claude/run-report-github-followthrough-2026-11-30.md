# Run report: GitHub follow-through of PD12–PD17 (D11, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-github-followthrough-2026-11-30.md` (Desktop's D11, from Phi's decision form
sheet `2026-11-30c`, submitted 09:55). Run by Claude Code on 2026-11-30, 10:03–11:40 (Europe/Paris), autonomously.
Decisions recorded as Decisions Log rows PD12–PD17 in `architecture.md`.

**Result:** 4 of the 5 code PRs merged on green checks (24 flaky test, 25 WCAG, 20 npm group, 26 Stripe ignore);
PR 22 closed; both leftover branches deleted. **P3 stopped: the msw 3 PR (27) is open and not merged** because it
conflicts with `main` outside the files the prompt allowed me to resolve (see P3).

## Checklist

- [x] 0.1 Live state matched: `main` = `origin/main` = `fa8db76`; WCAG `0612ef9`; msw `8f170d8`; `a696816` in
      `main`; open PRs 5, 12, 13, 20, 22; `gh` signed in as 471k; tree clean
- [x] 0.1 Removed `.git/objects/maintenance.lock` (0 bytes, 09:45, no `git.exe` running)
- [x] P1 Flaky test fix: PR 24 merged
- [x] P2 WCAG: PR 25 merged
- [ ] **P3 msw 3: PR 27 opened, STOPPED (conflict in `package.json` / `pnpm-lock.yaml`)**, not merged
- [x] P4 Dependabot PR 20 merged (after one `@dependabot rebase`)
- [x] P5 Stripe ignore: PR 26 merged; PR 22 closed with the comment
- [x] P6 MySqlConnector 3.x: none open; standing pre-approval recorded (PD15)
- [x] P7 `release/2026-11-30` and `docs/apply-decisions-followup-2026-11-30` deleted
- [x] Close: Decisions Log PD12–PD17, prompt filed, this report, docs PR

## PRs

| PR | What | Head | Required checks | Result |
|---|---|---|---|---|
| [24](https://github.com/471k/synthcrate-app/pull/24) | `test(plays): stop the address check matching hex digits by chance` | `7051109` | 8/8 pass | merged 10:20 → `aedad8e` |
| [25](https://github.com/471k/synthcrate-app/pull/25) | WCAG 2.5.3 label-in-name fixes | `0612ef9` | 8/8 pass | merged 10:20 → `3631f0b` |
| [27](https://github.com/471k/synthcrate-app/pull/27) | msw 3 migration | `8f170d8` | none ran (merge conflict) | **open, not merged** |
| [20](https://github.com/471k/synthcrate-app/pull/20) | Dependabot npm minor-and-patch group, 10 updates | `f75a600` (rebased) | 8/8 pass, e2e incl. axe-core 4.14.1 | merged 11:08 → `b0e9ac8` |
| [26](https://github.com/471k/synthcrate-app/pull/26) | `chore(deps): ignore Stripe.net majors while Billing is dormant` | `3f7e421` | 8/8 pass | merged 11:09 → `baf9aee` |
| [22](https://github.com/471k/synthcrate-app/pull/22) | Dependabot Stripe.net 53.2.0 | `f6c4388` | — | closed 11:09 with the PD14 comment |
| docs | `docs(decisions): record PD12-PD17 and the follow-through run report` | — | see the PR | see the handoff |

All merges: `gh pr merge <n> --merge` (merge commit), no `--admin`, no `--delete-branch`, no update-branch needed
(`strict=false`; each PR's CI ran on its merge ref with `main`). PRs 25 and 26 were opened early so their CI ran in
parallel; they were merged in the prompt's order, each only after the PR before it.

**PR states.** Before: open 5, 12, 13, 20, 22. After: open **12, 13, 27, 28** (plus this docs PR until it merges); merged
20, 24, 25, 26; closed 22 (by this run) and 5 (by Dependabot, superseded by 28).

## P1. Flaky test (PD16)

`PlayIdentity.IpPrefixHash` returns `Convert.ToHexStringLower(HMACSHA256(...))`, and the test class uses a random
`Pepper` per run, so `NotContain("203")` failed whenever the digest happened to contain those three digits. Now:
`hash.Should().MatchRegex("^[0-9a-f]{64}$").And.NotContain("203.0.113")`, with a comment; the pepper assertion is
unchanged. Proof: filtered test 30/30 green in a loop; unit suite 1822/1822; `dotnet format` clean.

## P2. WCAG (PD12)

Pushed `fix/wcag-label-in-name-2026-11-29` as is; body summarised from
`run-report-wcag-label-in-name-2026-11-29.md`. Green, merged.

## P3. msw 3 (PD12): STOPPED

Pushed `chore/msw-3-2026-11-29` and opened PR 27. GitHub reported it `CONFLICTING`, so no checks ran.
`git merge-tree origin/main chore/msw-3-2026-11-29` gives conflicts in **`frontend/package.json` and
`frontend/pnpm-lock.yaml`**; `PublicCreatorPage.test.tsx` (shared with WCAG) auto-merges.

Cause: the branch was cut from `a696816`, before the Dependabot merges of the 04:00 follow-through (jsdom 31,
@microsoft/signalr 11, @hookform/resolvers 7, @testing-library/jest-dom 8). The msw line in `package.json`
(`"msw": "^3.0.7"`) sits right under the `jsdom` line that moved to `^31.0.1`, and both sides rewrote the lockfile.
The WCAG change was not the cause (`git merge-tree` of WCAG against msw is clean).

The prompt allowed a local resolution only if every conflict was in the three shared test files, so P3 stopped:
no merge into the branch, no push, PR 27 left open. **The fix is small but needs a go-ahead:** merge `origin/main`
into the branch, take `main`'s `package.json` plus `"msw": "^3.0.7"`, regenerate `pnpm-lock.yaml` with
`corepack pnpm install` (not hand-merged), run `tsc -b`, lint, Vitest, build and Playwright, then push normally and
merge on green.

**PR 5:** not touched by hand (§2). After PR 20 merged, Dependabot rebased it (`eb843ee` → `a28cc55`) and then, at
11:11, **closed it itself as "Superseded by #28"** and opened **PR 28** (msw 2.15.0 → 3.0.8 on current `main`). PR 28 is
not on this run's list, so it was left alone. It bumps msw only, without the 55-file `onUnhandledFrame` rename, so it
would fail `tsc -b`; Dependabot should close it once PR 27 is in `main`.

## P4. Dependabot PR 20 (PD13)

Not rebased by Dependabot within 30 minutes of the WCAG merge (10:20–10:51); commented `@dependabot rebase` once at
10:51; Dependabot rebased in place at 10:55 (`9b8d6ca` → `f75a600`, same 10 updates). All 8 checks green, including
the e2e job on `@axe-core/playwright` 4.14.1: no `label-content-name-mismatch` now that the WCAG fix is in `main`.
Merged. Dependabot deleted its head branch itself.

## P5. Stripe.net (PD14)

`.github/dependabot.yml`, `nuget` entry, `ignore:` list: the comment line and the `Stripe.net` /
`version-update:semver-major` rule as specified (YAML parse checked). Merged, then PR 22 closed with the prompt's
comment, word for word.

## P6. MySqlConnector 3.0 (PD15)

None open (checked before and after P5: `gh pr list --search MySqlConnector` empty; the old
`dependabot/.../MySqlConnector-3.0.0` branch was already gone at the start of the run). Standing pre-approval
recorded as PD15.

## P7. Leftover branches (PD17)

`git merge-base --is-ancestor` returned 0 for both `origin/release/2026-11-30` (`50bbe9a`) and
`origin/docs/apply-decisions-followup-2026-11-30` (`17c3b34`) against `origin/main`; deleted with one
`git push origin --delete`. No other branch deleted.

**Head branches this run leaves on GitHub** (auto-delete after merge is not decided; for Phi's next form):
`fix/flaky-play-identity-test`, `fix/wcag-label-in-name-2026-11-29`, `chore/dependabot-ignore-stripe`,
`docs/github-followthrough-2026-11-30` (merged), and `chore/msw-3-2026-11-29` (PR 27, open). Older ones still there:
`chore/local-redis-port`, `chore/run-skill`.

## Local checks on final code (`main` = `baf9aee`; the docs PR adds docs only)

| Check | Result |
|---|---|
| `dotnet build -c Release` | 0 errors |
| `dotnet format --verify-no-changes` | exit 0 |
| Unit | 1822 passed |
| Integration (Docker) | 344 passed |
| `pnpm install --frozen-lockfile` | OK (PR 20's lockfile) |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings (existing) |
| Vitest | 1430 passed (140 files) |
| `vite build` | OK |
| Playwright, both projects (`PLAYWRIGHT_PORT=5098`) | 172 passed |

## Deviations

- PRs 25 and 26 were opened before the PR ahead of them merged, so CI ran in parallel. Merges kept the prompt's
  order. No other deviation.
- P3 stopped per the prompt's rule (above).

## Open decisions (for Phi)

- **msw 3 (PR 27):** allow merging `main` into the branch with a regenerated lockfile (recommended; the steps are in
  P3), or redo the branch from `main`. Either way, PR 28 is then closed by Dependabot (or by hand, on a go-ahead).
- Auto-delete PR head branches after merge (repository setting): not decided; list above.

## Help surfaces

No Help change: test hygiene (P1), an already-reported a11y name fix with no visible text change (P2, greps in its
own run report), dependency config and bumps (P4, P5), branch cleanup (P7), docs.

## Known gaps

- msw 3 is not in `main`; Dependabot's PR 28 (msw 3.0.8, bump only) stays open until PR 27 lands.
- PD4 (private audio bucket) and PD7 (Microting EF provider) are still waiting for their own prompts.

## Self-check

- [x] `main` == `origin/main` after the docs PR merge (checked in the handoff refresh)
- [x] Merged or skipped with a reason: 24, 25, 20, 26 merged; 27 skipped (P3 conflict); no MySqlConnector 3.x PR; docs PR
- [x] PR 22 closed with the comment; 12, 13 untouched; 5 state recorded (closed by Dependabot, superseded by 28)
- [x] The two leftover branches deleted; no other branch deleted
- [x] No closing keyword with a `#` number in any commit message or PR body from this run (grep below)
- [x] No secret anywhere (the gitleaks hook passed on every push); `c2508a9` not in `main`

## Verify locally

```bash
git fetch origin && git rev-parse --short main origin/main
gh pr list --state open --json number,title           # 12 13 27 28
git log origin/main --since=2026-11-30T09:00 --format=%B | grep -iE "(close|fix|resolve)[sd]? #[0-9]+"   # empty
git merge-base --is-ancestor c2508a9 origin/main; echo $?   # 1
git merge-tree --write-tree --name-only origin/main origin/chore/msw-3-2026-11-29   # the P3 conflict
dotnet test tests/SynthCrate.UnitTests -c Release --filter "FullyQualifiedName~TheHash_NeverContainsTheAddress"
```
