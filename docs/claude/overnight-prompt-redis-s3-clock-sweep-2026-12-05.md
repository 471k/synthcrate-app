# Prompt: the held Redis and S3 updates, the Clock sweep fix, the TODO refresh (D46, 2026-12-05)

**Requester:** Phi · **Origin:** form sheet `2026-12-05h`, submission `pab090e6nvsjq8ktqagh`, 20:21 (Paris): PD79 (a) one
careful run per package; PD80 (a) the AI review request stays allowed on taken-down work; PD81 (a) delete the six merged
branches. Facts from `code-instructions-desktop-2026-12-05d.md` and live git read by Desktop at 20:22–20:25. · **Mode:**
fully autonomous, no user present. Never stop to ask; a STOP ends that part and is reported; later parts go on.
**GitHub:** PD79 (a) covers **Parts A and B only**: each one PR merged when the **7** required checks pass, merge commit,
the second from the updated `main`. **Parts C and D have no go-ahead:** commit locally, push nothing; Desktop asks Phi
after this run. No direct push to `main`, no force-push, no `--admin`, no empty commits, no closing keyword followed by
`#<number>`. No checks within 10 minutes → close and reopen the PR once. Poll `gh run list --commit <full sha>`; allow 30
minutes for post-merge CI (a later merge's `cancel-in-progress` can cancel an earlier run: record it, the later run
covers it). PR bodies end with your session's attribution lines. **Dependabot:** never close, comment on or push to its
PRs (#56, #63 today; Dependabot may close or replace them itself once `main` has the versions: record what it does).
**Test rule (PD65)** and D43's rule: a test that fails on every run → compare with a `main` worktree before calling it a
flake. Local Playwright `PLAYWRIGHT_PORT=5180`; stop the run-skill Vite (5099) first. **LF rule** for `claude-shared`
(`printf '%s\n' … >> log.md`, Python `newline=""`, CR bytes counted with Python); the consultation `TODO.md` stays CRLF.

## 0. Live-state check and housekeeping (STOP and report if a line differs)
```bash
git status --short                                           # empty
git branch --show-current                                    # main
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # f27c6a6 twice
gh pr list --state open --json number,author                 # #56, #63 (dependabot) only
# PD81 (a): safe delete only; a refusal is recorded, never -D
git branch -d docs/ddex-followups-2026-12-05 feat/route-splitting-2026-12-05 fix/taken-down-release-edits-2026-12-05 \
  feat/route-prefetch-2026-12-05 chore/deps-safe-2026-12-05
cd "../Engineering Consultation" && git status --short && git rev-parse --short main   # empty; 220432d
git branch -d docs/todo-reconcile-2026-12-05
```
Baseline on `f27c6a6`: unit 2067, integration 497, Vitest 1707, Playwright 246, `test:csp` 14, lint 0/7; entry 296.3 KB of
325 KB (PW3).

## 1. Decisions
Taken: PD75 (taken-down lock, #60), PD77 (prefetch, #61), PD78 (triage; Redis and S3 held in D45 with these reasons:
Redis 3.5.0 has a source-break note on `HashSlot`, new interface members and connection-behaviour changes; S3 4.1.4 is a
client regenerated from its Smithy model and no CI test talks to R2), **PD79 (a)**, **PD80 (a)**, PD81 (a). Open, not to
be guessed: anything Part A or B shows that would change behaviour users or operators see (report it, don't merge).

## Part A. StackExchange.Redis 3.4.35 → 3.5.0 (PD79 a) — branch `chore/deps-redis-2026-12-05` from `main`
On `f27c6a6` the package is referenced in `SynthCrate.Application/SynthCrate.Application.csproj:14` and
`SynthCrate.Infrastructure/SynthCrate.Infrastructure.csproj:22` (both `3.4.35`). Bump both to `3.5.0`, nothing else.
1. Read the 3.5.0 release notes; list each breaking or behavioural item and whether the app's code touches it
   (`grep` for `HashSlot`, `IDatabase`/`IConnectionMultiplexer` implementations or mocks, `ConfigurationOptions`
   settings, `ConnectionMultiplexer.Connect*`). Fix compile breaks only; no behaviour changes.
2. Build; unit; integration (Docker). Name every Redis-backed integration class and its result in the report (on
   `f27c6a6`: `RedisAiDetectionQuotaIntegrationTests`, `PlayEndpointTests`, `BillingRateLimitingTests`,
   `CspReportRateLimitingTests`, `RateLimiterAsyncOnlyTests`, `AiDetectionJobTests`, `AiDetectionWiringTests`,
   `NotificationPreviewLinkTests`, `ExchangeRateEndpointTests`, … `grep -rl Redis tests/` for the full list).
3. Live smoke with the run skill (`start.sh`), against the real Redis container: a rate-limited endpoint returns 429
   after its limit (pick one from the API's rate-limit policies, e.g. `preview-link` or `public-read`, and record which);
   the play/dedupe path if `Plays:IngestionEnabled` can be on locally (otherwise say so); `docker restart` of the Redis
   container while the API runs, then the same endpoint answers again within the client's reconnect (record the time);
   no new warnings in the API log. `stop.sh`.
4. Full suite (backend, Vitest, Playwright, `test:csp`, `check:bundle`). Commit `chore(deps): StackExchange.Redis 3.5.0
   (PD79)`; records commit (below). PR `chore(deps): StackExchange.Redis 3.5.0, checked against local Redis`; body: the
   notes table, the integration list, the smoke results. Merge on green; pull (no npm change, so no `pnpm install`).

## Part B. AWSSDK.S3 4.1.3 → 4.1.4 (PD79 a) — branch `chore/deps-s3-2026-12-05` from the updated `main`
Referenced in `SynthCrate.Infrastructure/SynthCrate.Infrastructure.csproj:10`. The app's S3 calls (`R2Service.cs`):
`GetPreSignedURL` (:34, :71, :90), `DeleteObjectAsync` (:95), `PutObjectAsync` (:129), `CopyObjectAsync` (:207),
`GetObjectMetadataAsync` (:220); also `R2AudioStorage.cs` and `R2ExportService.cs`. Local dev has no S3 stand-in
(`docker-compose.yml` services: mysql, redis, vault, the observability stack, api, frontend); without R2 config the app
uses `NullAudioStorage`.
1. Read the 4.1.4 notes; list behavioural items (endpoint resolution, path vs virtual-host style, checksum defaults,
   presign changes) and whether `InfrastructureServiceExtensions.cs` / `AudioStorageRegistration.cs` config touches them.
2. Before bumping, on `main`: a throwaway harness (a test project file or script under a temp folder, **not committed**)
   that builds the app's `AmazonS3Config` exactly as `InfrastructureServiceExtensions.cs` does, with a dummy account id
   and dummy keys, a fixed clock if the SDK allows one, and prints the presigned PUT and GET URLs for one key: host,
   path, query parameter names (values redacted). Run it on 4.1.3 and 4.1.4; the structure must match (same host style,
   same parameter set, region `auto` or whatever the app uses). A difference → STOP Part B and report.
3. Round trip against a throwaway S3-compatible container (for example `minio/minio`, run with `docker run` for this
   check only, not added to compose; flag the image in the report): Put, presigned PUT via `curl`, HEAD
   (`GetObjectMetadata`), Copy, presigned GET, Delete, on 4.1.3 then 4.1.4, through the app's `R2Service` methods.
   Record each result. If the container can't be pulled (network allowlist), record that and rely on step 2 plus the
   suites; say so plainly in the report.
4. Bump; build; full suite. Commit `chore(deps): AWSSDK.S3 4.1.4 (PD79)`. PR `chore(deps): AWSSDK.S3 4.1.4, presign and
   round trip compared`; body: the notes table, step 2's comparison (no secrets, values redacted), step 3's table or why
   it couldn't run. Merge on green; pull. Remove the container and the harness.

**Records** (in Part A's branch, as its second commit, body `[skip-help-sync]`): Decisions Log rows **PD79** (the run per
package and what was exercised; fill Part B's line in Part B's PR) and **PD80** ("the creator's AI review request stays
allowed on taken-down work: it contests a score and changes nothing about the work; Phi 2026-12-05"). Help: **no Help
change** in Parts A and B.

## Part C. Clock sweep (local only, no go-ahead) — branch `fix/clock-sweep-redis-2026-12-05` from the updated `main`
Facts: `.github/workflows/clock-sweep.yml` has failed every run since 2026-11-30 (last success 2026-11-29); only
`RedisAiDetectionQuotaIntegrationTests` fails (3–7 tests per backend leg; leap-day, dst-autumn, year-end,
tirane-midnight, utc-midnight, midday; dst-spring and all frontend legs pass), with `RedisTimeoutException` on `FLUSHDB`
in `InitializeAsync`. The workflow fakes the clock in the test host only (`LD_PRELOAD` + `FAKETIME`,
`FAKETIME_DONT_FAKE_MONOTONIC=1`, lines 100–122); the `midday` leg is its control, so a failure there means faketime
itself breaks the test.
1. Re-run the latest failed sweep's logs (`gh run view --log-failed`) and confirm the above on the newest run (after Part
   A, Redis 3.5.0 may change it: check the sweep's state with the new client too, see step 3).
2. Root cause, from live source: how the test's Redis connection is created (timeouts, `SyncTimeout`/`AsyncTimeout`,
   `ConnectTimeout`, heartbeat) and why a faked wall clock breaks it while monotonic time is real. Fix the **test or the
   workflow**, not app code, in the narrowest way that keeps the class meaningful: e.g. give that connection explicit
   timeouts that don't read the wall clock, or run that class outside the faked step with a one-line reason in the
   workflow. Excluding the class without a reason is not acceptable.
3. Prove it locally: run the class under libfaketime the way the workflow does (WSL/Linux container if needed), on the
   `midday` and `leap-day` moments at least, and record both. The `workflow_dispatch` proof needs a push: list the exact
   command for the next run (`gh workflow run clock-sweep.yml --ref <branch>`), don't run it.
4. Commit `fix(ci): keep the Redis quota tests working under the Clock sweep's faked clock` (scope per the files you
   change); no Help change. **Don't push.**

## Part D. Consultation TODO refresh (local only, no go-ahead) — branch `docs/todo-refresh-2026-12-05` from `main` (`220432d`)
`TODO.md` (CRLF, 268 lines after #11). Fix only: line 6 "Reconciled 2026-12-05 against app `main` `bb169c6`" → the app
`main` after Parts A and B; the §0 phrase "The D43 run … is built and committed on local app branches only, waiting for
PD75/PD76" → what happened (merged in D45, PR numbers); the §0 state line (`062222c` / #58) → app `main` and open PRs at
the time you write; Done lines for #60, #61, #62, #59, and Parts A/B's PRs; tick PD75's edits lock, PW-Q1 (PD77) and the
Dependabot triage (PD78) with evidence; the Clock sweep item gets a *Now:* note pointing at Part C's local branch. CR
bytes = line count before and after. Commit `docs(todo): refresh after D45 and D46`. **Don't push.**

## Do not touch
App behaviour (Parts A and B are version bumps plus compile fixes only); moderation, appeals, detection, the label rule;
Discover's layout tests; `sw.js`; the dormant modules; `chore/extraction`, `chore/codeql-and-local-redis`, commit
`c2508a9` (the repo is public); CD stays disabled; `docker-compose.yml`; `.env` (never print a value); Dependabot's PRs.
No new packages (the throwaway S3 container is a local check, not a dependency). No secrets in the harness output, the
report or any commit (dummy keys only, values redacted). Constraints as always: TypeScript strict, no `any`; explicit
C# types; Serilog only; no PII in logs.

## Self-check per branch
Clean build; suites green (or PD65 applied, both failures recorded); `dotnet format --verify-no-changes`; only the files
the part names changed (`git diff --stat main`); no do-not-touch drift; no secret in any file.

## Close
Run report `docs/claude/run-report-redis-s3-clock-sweep-2026-12-05.md` and the prompt copy, in Part A's records commit
(Part B's and C's results go in the code report, plus a short "after A" note in Part B's PR body).
`claude-shared\handoffs\code-report-redis-s3-clock-sweep-2026-12-05.md`: §0 deletions; Parts A–B PRs, merge commits,
checks, post-merge CI, what Dependabot did with #56/#63; Part C root cause, fix, local proof, the dispatch command; Part D
diff summary; local branches left (C, D) waiting for a go-ahead; new baseline; README row verbatim. Handoff refresh; LF
log lines.
