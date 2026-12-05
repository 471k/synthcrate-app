# Prompt: push the Clock sweep fix and the TODO refresh (D47, 2026-12-05)

**Requester:** Phi · **Origin:** form sheet `2026-12-05j`, submission `vakqrvntu7mk1hu62at6`, 23:02 (Paris): PD82 (a) push the
Clock sweep fix as a PR and merge when the PR's own sweep is green and the 7 required checks pass; PD83 (a) fix the TODO's
two stale lines, then PR and merge. Both in `desktop-decisions-2026-11-30.md`. Facts from
`code-instructions-desktop-2026-12-05e.md` and live git read by Desktop at 22:47 and 23:03. · **Mode:** fully autonomous,
no user present. Never stop to ask; a STOP ends that part and is reported.
**GitHub:** the two branches below only. App: one PR, merged when the **7** required checks **and** every leg of the PR's
own Clock sweep run are green, merge commit. Consultation: one PR, no required checks, merge after opening. No direct push
to `main`, no force-push, no `--admin`, no empty commits, no closing keyword followed by `#<number>`. No checks within 10
minutes → close and reopen the PR once. Poll `gh run list --commit <full sha>` (the sweep is the `clock-sweep.yml`
workflow; it takes longer than CI: allow up to 60 minutes). PR bodies end with your session's attribution lines.
Dependabot: never close, comment on or push to its PRs; record their state.
**Line endings:** `claude-shared` stays LF (`printf '%s\n' … >> log.md`). The consultation `TODO.md` is CRLF in the working
copy and LF in the repository (checkout conversion): keep it that way; prove with CR bytes counted in Python on the working
copy (= line count) before and after, and `git show HEAD:TODO.md` with 0 CR.

## 0. Live-state check (STOP and report if a line differs)
```bash
git status --short                                               # empty
git branch --show-current                                        # main
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main    # f9c7d10 twice
git rev-parse --short fix/clock-sweep-redis-2026-12-05           # 9c3d021
git diff --stat main fix/clock-sweep-redis-2026-12-05            # .github/workflows/clock-sweep.yml only (9+, 1-)
git ls-remote --heads origin fix/clock-sweep-redis-2026-12-05    # nothing
gh pr list --state open --json number,author                     # #56, #63 (dependabot), or fewer if Dependabot closed them
gh run list --workflow clock-sweep.yml --limit 3                 # record: the scheduled runs, still failing on main
cd "../Engineering Consultation"
git status --short                                               # empty
git rev-parse --short main; git rev-parse --short origin/main    # 220432d twice
git rev-parse --short docs/todo-refresh-2026-12-05               # 8f23754
```

## Part A. The Clock sweep fix (PD82 a) — `fix/clock-sweep-redis-2026-12-05`
The branch (`9c3d021`, D46 Part C) adds `FAKETIME_FORCE_MONOTONIC_FIX=0` to the test host's runsettings in
`.github/workflows/clock-sweep.yml`, with comments. Root cause (D46): libfaketime turns on its monotonic fix by itself on
Ubuntu 26.04's glibc, and .NET's timed waits (`Monitor.Wait`, `SemaphoreSlim.Wait`, `ManualResetEventSlim.Wait`) then
return at once, so StackExchange.Redis's synchronous calls give up; `RedisAiDetectionQuotaIntegrationTests` (added
`ec6e696`, after the last green sweep) fails on every leg, including the `midday` control.
1. `git checkout fix/clock-sweep-redis-2026-12-05 && git merge main` (should be a no-op or a fast merge; any conflict:
   STOP Part A).
2. Records commit (body `[skip-help-sync]`): Decisions Log row **PD82** in `docs/claude/architecture.md` (four cells, with
   "By"): the cause, the one-line switch, the class still runs under the faked clock (not excluded), the local proof (fails
   every run without the switch, 6/6 with it, full suites green at `midday`, `leap-day`, `year-end`); run report
   `docs/claude/run-report-clock-sweep-todo-push-2026-12-05.md` (short: D46 Part C's proof, this run's PR and sweep
   results); prompt copy `docs/claude/overnight-prompt-clock-sweep-todo-push-2026-12-05.md`. No app code, no test code,
   no Help change.
3. Push; PR `fix(ci): keep the Redis quota tests working under the Clock sweep's faked clock`; body: cause, the switch,
   D46's local table, "report-only workflow; no app change; no Help change".
4. Wait for the 7 required checks and the PR's Clock sweep run (its `pull_request` trigger watches `clock-sweep.yml`).
   Record every leg (backend moments and frontend legs) with its result. **All green** → `gh pr merge <n> --merge`;
   `git checkout main && git pull --ff-only`; `git branch -d fix/clock-sweep-redis-2026-12-05`. **Any red leg** → don't
   merge, leave the PR open, record the failing leg and its first error (`gh run view <id> --log-failed`), and say whether
   it's the same `RedisTimeoutException` or something new.
5. If the sweep didn't start on the PR within 15 minutes, start it once with
   `gh workflow run clock-sweep.yml --ref fix/clock-sweep-redis-2026-12-05` and use that run instead (record it).
6. After the merge, note the next scheduled sweep on `main` (03:17 UTC) in the code report; if your session is still open
   then, record its result; otherwise say it's for Desktop to check.

## Part B. The TODO refresh (PD83 a) — consultation `docs/todo-refresh-2026-12-05`
`git checkout docs/todo-refresh-2026-12-05 && git merge main` (no-op expected). Then, in `TODO.md` only:
1. Tick the §0 "Engineering open" item about `docs/preview-check-2026-12-05`: "done: merged in #57 (`a7920de`), branch
   deleted (PD74)".
2. Backlog item 5: replace "What an owner may still change on a taken-down release is PD75 (open)" with "PD75 decided
   (2026-12-05) and carried out in #60 (`29b5542`): a taken-down release and its tracks are locked for their owner".
3. The Clock sweep item: after Part A, "fixed: #<n> (`<merge>`), PD82; first green scheduled sweep on `main`: <date or
   'not yet run'>" (tick it only if a scheduled sweep on `main` has already passed; otherwise leave it open with that *Now:*
   note).
4. The §0 state line: app `main` after Part A, open PRs at the time you write (Dependabot's state included).
Commit `docs(todo): tick the preview-check and PD75 lines, record PD82`. Push; PR `docs(todo): refresh after D45–D47` in
`471k/synthcrate`; no required checks → merge; `git checkout main && git pull --ff-only`;
`git branch -d docs/todo-refresh-2026-12-05`.

## Do not touch
App code, tests, every other workflow (`ci.yml`, `codeql.yml`); the sweep's moments and legs; `docker-compose.yml`, `.env`;
moderation, detection, the label rule; `chore/extraction`, `chore/codeql-and-local-redis`, commit `c2508a9` (the repo is
public); CD stays disabled; dormant modules stay off; Dependabot's PRs; `docs/todo-2026-11-29` in the consultation repo.
No new packages, no secrets, no PII.

## Self-check
App: `git diff --stat main` before the merge lists only `clock-sweep.yml` and the three `docs/claude/` files. Consultation:
only `TODO.md`, CR bytes = line count in the working copy, 0 CR in the committed blob.

## Close
`claude-shared\handoffs\code-report-clock-sweep-todo-push-2026-12-05.md`: both PR numbers and merge commits, the sweep's
per-leg table, the 7 checks, post-merge CI, the 03:17 UTC sweep (result or "for Desktop to check"), Dependabot's PRs, new
baseline (unchanged expected: 2067/497/1707/246/14), README row verbatim. Handoff refresh; LF log lines.
