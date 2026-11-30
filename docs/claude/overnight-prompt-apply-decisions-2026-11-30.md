# Overnight master prompt: carry out Phi's 2026-11-30 decisions (push, PRs, Decisions Log) (D8)

**Requester:** Phi · **Origin:** the decision form, submission of 2026-11-30 00:43, recorded in
`claude-shared\handoffs\desktop-decisions-2026-11-30.md`. Phi's comment authorises the GitHub follow-through
("make sure you do all the rest like closing PRs and everything necessary"). · **Mode:** fully autonomous, no user
present. Never stop to ask. STOP rules below are hard: a STOP in a phase skips that phase and everything that depends
on it; record why in the run report and continue with what doesn't depend on it.
**Run order:** after `desktop-prompt-wcag-label-in-name-2026-11-29.md` and `desktop-prompt-msw3-migration-2026-11-29.md`
(Phi chose "run both now"). Those two only add local branches; this run doesn't merge or push them.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27).

**This run, and only this run, is authorised to:** push `main` to `origin` once (§P3); close PRs #14, #15, #17 with a
one-line comment; merge PRs #4, #7, #9, #3, #6, #16 and #8 on GitHub when their checks are green. Nothing else on
GitHub: no other PR closed, merged or commented, no other branch pushed, no release, no deploy.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main                                   # 8b5d0de
git rev-list --count origin/main..main                       # 30
git rev-list --count main..origin/main                       # 0  (GitHub has nothing local main lacks)
git rev-parse --short chore/small-fixes-2026-11-29           # a696816
git rev-parse --short docs/dependabot-triage-2026-11-29      # 3339864
git merge-base --is-ancestor c2508a9 main; echo $?           # 1  (c2508a9 must NOT be in main's history)
git status --short                                           # empty
gh auth status                                               # logged in, with repo scope for 471k/synthcrate-app
```
`fix/wcag-label-in-name-2026-11-29` and `chore/msw-3-2026-11-29` may exist (from the two runs before this one);
they are left alone. If `gh` isn't installed or authenticated: do P1–P2 (local), then STOP before P3 and report.

### 0.2 Run report
`docs/claude/run-report-apply-decisions-2026-11-30.md`: checklist P1–P6 + Close, every command's result, PR
states before and after.

---

## 1. Decisions (from the form, 2026-11-30 00:43; record each in the Decisions Log in P1)
| ID | Decision | Effect in this run |
|---|---|---|
| PD1 | Push scope: merge `chore/small-fixes-2026-11-29` and `docs/dependabot-triage-2026-11-29` into `main`, push once | P2, P3 |
| PD2 | Stage 4 data gate closed: no SynthCrate environment ever held real user data | Decisions Log row only |
| PD3 | D11b confirmed: 410 for moderation takedowns, 404 for other hidden states | Row: "D11b confirmed by Phi" |
| PD4 | Audio originals go to a separate private bucket (build before the first deployment) | Row only; build is a separate prompt (§4) |
| PD5 | robots.txt deviation confirmed | Row: "confirmed by Phi" |
| PD6 | Local AI detection: document only (done, `2879fb9`) | Row only |
| PD7 | EF Core 10: stay on EF Core 9 now; move to the Microting provider as a planned change before launch; hold #10–#13 | Row only; #10–#13 stay open, untouched |
| PD8 | MediatR: take 15.0.0 now (PR #8). The licence question stays with Finance/Legal and doesn't block it | P5 merges #8 |
| PD9 | .NET 11 PRs #14, #15, #17: close; Dependabot ignore rule for majors of `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`, `Serilog.AspNetCore` | P1 adds the rule; P4 closes the PRs |
| PD10 | Merge the merge-ready Dependabot PRs after the push, in the triage report's order | P5 |
| PD11 | Run the WCAG and msw 3 prompts now | Done before this run |
Rows are dated 2026-11-30, "Phi (decision form, 2026-11-30 00:43)", each with a one-line reason from the form.

## 2. Do not touch
| What | Why |
|---|---|
| `chore/extraction`, commit `c2508a9`, any branch other than `main` | Public repo. Push `main` only, and only after the 0.1 ancestry check. |
| Force-push, history rewrite, `--no-verify` | Never. |
| PRs #2, #5 (wait for the WCAG and msw branches), #10–#13 (held by PD7) | Not decided for this run. |
| `fix/wcag-label-in-name-2026-11-29`, `chore/msw-3-2026-11-29` | Phi reviews them; next push. |
| CD, deploys, releases | CD stays disabled. |
| Dormant modules; the EF provider; MediatR licence keys | Unchanged; never add a key. |
| `.env`, Vault, secrets | Never read or print values. |
| The consultation repo (`Engineering Consultation`) and its `docs/todo-2026-11-29` branch | Not in this decision. |

## 3. Constraints (restated)
No new packages beyond the Dependabot PRs Phi approved. RTK Query, no `useEffect` for data fetching; TypeScript strict,
no `any`; explicit C# types; MediatR + FluentValidation with a validator per endpoint; `.RequireAuthorization` on every
endpoint; `OwnershipGuard` + 404 tests: none of these change here, and a PR that breaks one is not merged. Never log
PII, no IPs in clear, no secrets in source, Serilog only. Build and test after every local merge; never push red.

---

## P1. Decisions Log and the Dependabot ignore rule (local branch)
```bash
git checkout main && git checkout -b docs/decisions-2026-11-30
```
- `docs/claude/architecture.md` Decisions Log: rows PD1–PD10 (§1). PD3 and PD5 say "confirmed by Phi" and point to
  the D11b and robots rows of 2026-11-28; PD4 and PD7 say what is planned and that nothing is built yet.
- `.github/dependabot.yml`, under the `nuget` entry (after `commit-message`):
  ```yaml
      ignore:
        - dependency-name: "Microsoft.Extensions.*"
          update-types: ["version-update:semver-major"]
        - dependency-name: "Microsoft.AspNetCore.*"
          update-types: ["version-update:semver-major"]
        - dependency-name: "Serilog.AspNetCore"
          update-types: ["version-update:semver-major"]
  ```
  Check the keys against GitHub's Dependabot options reference first and record the URL. Add a YAML comment: "Majors
  track the .NET release; remove when the app moves to a new .NET (PD9, 2026-11-30). Also silences majors of
  Microsoft.AspNetCore.Identity/DataProtection.EntityFrameworkCore, which move with the EF provider change (PD7)."
- Commits: `docs(decisions): record Phi's 2026-11-30 decisions` and `chore(deps): ignore .NET major updates until the next .NET move`.
**Help:** no Help change (no user surface). **Benchmark:** Dependabot ignore rules are GitHub's documented way to
pin a major line.

## P2. Merge into local `main` and verify
```bash
git checkout main
git merge --no-ff chore/small-fixes-2026-11-29 -m "Merge chore/small-fixes-2026-11-29: D3 small fixes"
git merge --no-ff docs/dependabot-triage-2026-11-29 -m "Merge docs/dependabot-triage-2026-11-29: Dependabot triage report"
git merge --no-ff docs/decisions-2026-11-30 -m "Merge docs/decisions-2026-11-30: Phi's 2026-11-30 decisions"
```
A conflict: the branches touch different files, so one is unexpected. Resolve it only if it's in
`docs/claude/architecture.md` Decisions Log rows (keep both sides' rows in date order); anything else: `git merge
--abort`, STOP P2–P5, report.
Then the full checks on `main`: build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint,
Vitest, `pnpm build`, Playwright both projects (`PLAYWRIGHT_PORT=5098`). Red → don't push; STOP P3–P5; report.
**Help:** no Help change beyond what the merged branches already carry (D3 P4's tour id).

## P3. Push `main` once
Pre-push checks, all must pass:
1. `git merge-base --is-ancestor c2508a9 main` → exit 1. `git branch --contains c2508a9` must not list `main`.
2. Secret scan over everything about to be published: run gitleaks (the binary, or the Docker image the
   `.githooks/pre-commit` script uses) on the range `origin/main..main`. Any finding → STOP P3–P5, report the
   file and rule only (never the value).
3. `git log --oneline origin/main..main | wc -l` → 30 plus the merge and P1 commits; list them in the report.
Then: `git push origin main` (no `--force`, no other refspec). If GitHub rejects the push (branch protection, push
protection): STOP P4–P5, report the message verbatim (minus any secret). Afterwards
`git rev-list --count origin/main..main` → 0. CI runs on the push; record its result (`gh run list --branch main
--limit 1`). If CI fails, don't merge any PR (skip P5), report.
**Help:** no Help change. **Benchmark:** none.

## P4. Close #14, #15, #17
For each: `gh pr close <n> --comment "Closed by maintainer decision (2026-11-30): the app stays on .NET 10 packages; majors are ignored until the next .NET move."`
Before closing, check the PR still targets the package in §1 of the triage report; if it changed, skip and report.
Dependabot may recreate a PR on its next run if the ignore rule isn't live; P1's rule is on `main` after P3, so that
should not happen. Record each PR's final state.

## P5. Merge the approved PRs, in order, one at a time
Order (triage report §2, plus PD8): **#4 → #7 → #9 → #3 → #6 → #16 → #8**.
For each PR:
1. Wait for Dependabot to rebase onto the new `main` (it does this when the base moves; if the PR still shows as
   behind after 15 minutes, comment `@dependabot rebase` once). Merge conflicts it can't resolve → skip this PR, report.
2. Wait for all required checks to finish green (`gh pr checks <n> --watch`, at most 30 minutes per PR). Red or
   timed out → skip this PR and every later PR that depends on it (#16 depends on #4), report.
3. `gh pr merge <n> --merge` (keep Dependabot's commit; not squash, not rebase, so the PR's checks match what lands).
4. `git checkout main && git pull --ff-only` and record the new head.
Total time box for P5: 4 hours; whatever's left is reported, not forced.
Don't touch #2, #5, #10–#13. After P5, run the full local checks once on the pulled `main` and record them.
**Help:** no Help change (dependency bumps; the triage found no user-visible change). **Benchmark:** merging
Dependabot PRs one at a time, on green CI, is GitHub's documented flow.

## P6. Handoff and records
- Run report complete: every PR's before/after state, CI links, head SHAs.
- Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new file for the new date): `main` head and that it equals
  `origin/main`; PRs left open (#2, #5, #10–#13) and why; the WCAG and msw branches waiting for review; the MediatR
  licence question still with Finance/Legal; PD4 and PD7 planned, not built. Append `claude-shared\log.md` lines with
  the real time.
- Move this prompt to `docs/claude/overnight-prompt-apply-decisions-2026-11-30.md`, committed with the run report on
  `main` as `docs(decisions): apply-decisions run report`. This is the only commit after the push. Push it as a
  normal fast-forward of `main` once its checks pass. That's the one exception to "push once", and it carries only
  these two docs.

---

## 4. Do not build blind (decided, built later by its own prompt)
- **PD4, private audio bucket.** Desktop writes `desktop-prompt-private-audio-bucket-<date>.md` next; it needs a
  second R2 bucket that Phi creates in Cloudflare (no public domain, `r2.dev` off).
- **PD7, Microting provider.** Planned before launch; Desktop writes the prompt when Phi asks for it.

## 5. Final self-check
- [ ] `main` == `origin/main` after P3 (and after P6's docs commit); no other branch pushed (`git ls-remote origin` shows no new heads).
- [ ] `c2508a9` not in `main`; gitleaks clean on the pushed range.
- [ ] #14, #15, #17 closed with the comment; #4, #7, #9, #3, #6, #16, #8 merged or skipped with a reason;
      #2, #5, #10–#13 untouched.
- [ ] Full checks green on the final `main`.
- [ ] Decisions Log rows PD1–PD10 present; Dependabot ignore rule present.
- [ ] Handoff refreshed; log lines appended.
