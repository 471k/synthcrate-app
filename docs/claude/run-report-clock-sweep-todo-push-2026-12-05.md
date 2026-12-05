# Run report: push the Clock sweep fix and the TODO refresh (D47, 2026-12-05)

Prompt: `docs/claude/overnight-prompt-clock-sweep-todo-push-2026-12-05.md` (Desktop's D47). Run by Claude Code on
2026-12-05, autonomously. Go-ahead: PD82 (a) and PD83 (a).

This report is in the PR's records commit, so it's written before the PR runs. The PR number, the 7 checks, the per-leg
results of the PR's own Clock sweep run, the merge commit and the consultation PR are in
`claude-shared\handoffs\code-report-clock-sweep-todo-push-2026-12-05.md`. Adding them here would take a second commit,
which would start the checks and the hour-long sweep again.

## 0. Live state

Every line of §0 matched:
- app `main` = `origin/main` = `f9c7d10`;
- `fix/clock-sweep-redis-2026-12-05` at `9c3d021`, local only, diff `.github/workflows/clock-sweep.yml` (9+, 1−);
- open PRs #56 and #63 (Dependabot);
- consultation `main` = `origin/main` = `220432d`, `docs/todo-refresh-2026-12-05` at `8f23754`.

The last three scheduled sweeps on `main` failed:

| Run | When (UTC) | Commit |
|---|---|---|
| 47517231424 | 2026-12-05 11:59 | `bb169c6` |
| 47265743910 | 2026-12-04 04:19 | `c5e12fd` |
| 47019050267 | 2026-12-03 02:21 | `ff49793` |

## Part A. The Clock sweep fix (PD82 a)

`git merge main` into the branch was a no-op (the branch already sat on `f9c7d10`).

### The change (`9c3d021`, D46 Part C)

`FAKETIME_FORCE_MONOTONIC_FIX=0` in the test host's runsettings (`Write the faked-clock runsettings` step), plus comments
in the header and above the step. No app code, no test code, no other workflow, and the moments and legs are unchanged.

### Cause

libfaketime 0.9.10 (Ubuntu 26.04 build `0.9.10+2024-06-05+gba9ed5b2-0.6build1`) turns on its "monotonic fix" for
`pthread_cond_timedwait` by itself when it detects a glibc it assumes needs it. Its README warns that the fix can make
`pthread_cond_timedwait()` time out too early.

A probe in that environment showed the effect on .NET: `Monitor.Wait`, `SemaphoreSlim.Wait` and
`ManualResetEventSlim.Wait` asked for 1000 ms and returned after 0–6 ms. `Task.Delay` waited the full second. This held
at a past and a future faked moment.

StackExchange.Redis uses those waits for synchronous calls and its write lock, so commands gave up before they were
written (`qs: 0`, `outbound=0KiB` in every `RedisTimeoutException`). The faked wall clock itself plays no part: the
library's own timeouts are monotonic.

### Local proof (D46)

Container `mcr.microsoft.com/dotnet/sdk:10.0-resolute` (Ubuntu 26.04.1) with CI's libfaketime build, Testcontainers
through the Docker socket, and MySQL 8.4 with the workflow's flags. The runsettings were taken verbatim from the edited
workflow.

| Run | `midday` | `leap-day` |
|---|---|---|
| `RedisAiDetectionQuotaIntegrationTests` on Redis 3.5.0 (`f9c7d10`), without the switch, 3 runs | 4, 6, 3 of 7 failed | 3, 3, 4 of 7 failed |
| The same, with the switch, 3 runs | 7/7 × 3 | 7/7 × 3 |
| The same class on Redis 3.4.35 (`f27c6a6`), with the switch | 7/7 × 3 | 7/7 × 3 |
| Full unit suite, with the switch | 2067/2067 | 2067/2067 |
| Full integration suite, with the switch | 497/497 | 497/497 |

At `year-end`, with the workflow's runsettings, unit was 2067/2067 and integration 497/497.

PD65: one unit test (`RedisConnectionWaitTests.GivesUpAfterTheMaximum_WhenRedisStaysDown`, a 200 ms wait asserted under
2 s) took 3 s once while the host was loaded. That class then passed 5 of 5 times, and the full unit rerun was entirely
green.

### Records (this commit)

- Decisions Log row **PD82**, with all four cells.
- This report.
- The prompt copy.
- **No Help change.**

## Part B. The TODO refresh (PD83 a)

This happens in the consultation repo (`471k/synthcrate`), so its results are in the code report.

## Known gaps

- The vstest runner still runs on the real clock. The workflow's note that faking it broke the runner's connection wait
  is probably the same libfaketime behaviour, but nobody has tried faking it again with the switch. Not in scope.
- Only GitHub's sweep run, recorded in the code report, proves the change on CI's runner. The local proof used the same
  OS image and package, not the runner itself.

## Verify locally

```bash
git diff main~1 main -- .github/workflows/clock-sweep.yml          # after the merge: the switch and its comments
gh run list --workflow clock-sweep.yml --limit 3                   # the PR's run, then scheduled runs on main
```
