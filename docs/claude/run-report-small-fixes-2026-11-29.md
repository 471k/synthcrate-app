# Run report: small fixes batch (D3, 2026-11-29)

Branch `chore/small-fixes-2026-11-29`, from local `main` at `8b5d0de`. Prompt:
`docs/claude/overnight-prompt-small-fixes-2026-11-29.md` (Desktop's D3, run autonomously at Phi's request, followed
by D2). Nothing pushed, merged or opened as a PR.

## Progress

- [x] 0 Live state matched: `main` `8b5d0de`, 30 ahead of `origin/main`, tree clean, no existing branch
- [x] P1 Delete the unused `TemplateRenderer` (`5d34758`)
- [x] P2 Redis quota integration test (`ec6e696`)
- [x] P3 Focus return on `AiGeneratorsAdminPage` (`bfe7ede`)
- [x] P4 Rename the creator profile tour id (`6f5dbcd`)
- [x] P5 docker-compose passes the SH Labs key (`b898806`)
- [x] P6 `stop.sh` reads `.env`; default Vite port 5099 (`e9faa92`)
- [x] P7 Playwright never reuses a foreign dev server (`c581e87`, committed after P8/P9 while its runs finished)
- [x] P8 Stale template text in the infra runbooks (`742fe5a`)
- [x] P9 Local setup notes for AI detection (`2879fb9`)
- [x] Close: Decisions Log SF1–SF3, this report

## Baseline (on `8b5d0de`, before any change)

| Check | Result |
|---|---|
| `dotnet build -c Release` | 0 warnings, 0 errors |
| Unit | 1822 passed |
| Integration | 337 passed |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings (existing) |
| Vitest | 1425 passed (140 files) on the 1st and 3rd run; the 2nd run had 1 failure that didn't recur (flake, file not captured) |

## P1. `TemplateRenderer` deleted

`git grep TemplateRenderer` outside `docs/` found only the file itself. Deleted; build clean; unit 1822 and
integration 337 green. The prompt was filed as `overnight-prompt-small-fixes-2026-11-29.md` in the same commit.
No Help change.

## P2. Redis quota integration test

`tests/SynthCrate.IntegrationTests/Infrastructure/RedisAiDetectionQuotaIntegrationTests.cs`: a class fixture starts
`redis:7-alpine` with Testcontainers' generic builder and a real `ConnectionMultiplexer` (`allowAdmin` so each test
flushes the database first). Seven tests, all through `IAiDetectionQuota` (the Infrastructure project grants
`InternalsVisibleTo` only to the unit tests, and none was added):

1. per-minute limit reached, refused until the next minute;
2. per-day limit, 3. per-month limit, each independently;
4. a refused reservation consumes no counter (minute, day and month all stay at 2);
5. a pause refuses reservations until it ends; the snapshot reports it, then clears;
6. every key written by reservations and the pause has a positive TTL (4 keys);
7. vendor usage values appear in the snapshot (both, then monthly only).

Integration: 344 passed (337 + 7). Deviations: the prompt's Testcontainers calls don't exist in 4.17.0
(`ContainerBuilder()` is obsolete and `UntilPortIsAvailable` was renamed); used `new ContainerBuilder("redis:7-alpine")`
and `UntilInternalTcpPortIsAvailable`. Finding: `aidetect:vendor-usage` has no TTL by design (one key, overwritten),
so the TTL test covers counters and the pause only. No Help change.

## P3. Focus return on `AiGeneratorsAdminPage`

Both dialogs now return focus with `onCloseAutoFocus`, as `AiDetectionAdminPage` does. Added beyond the copied
pattern: the opener can be **disabled** when the dialog closes (the row button while the save runs; the publish
button while saving and again once the field is cleared), and a disabled button can't take focus. So:
- row dialog: focus goes back to the row button; after a confirmed save, if focus fell to `<body>`, it's put back
  on the row button (same DOM node, which may now read "Put back");
- wording dialog: focus goes back to the publish button, or to the wording field when the button is disabled.

Tests (in the existing `TrackPages.test.tsx` describe block): cancel and confirm for each dialog; focus is on the
opener (or the field) and never on `<body>`. Both tests fail against the old component and pass with the fix.
Tracks Vitest 52 passed. No Help change (no visible change). Benchmark: WCAG 2.1 SC 2.4.3.

## P4. Tour id rename

`creator-portfolio-nav` → `creator-profile-nav` in the four files. Tour completion is stored per role on the server
(`useMarkOnboardingTourCompleteMutation({ role })`), not per step id, so no step re-shows. Help and layout Vitest:
205 passed. **Help:** `creatorTour.ts` step 1 selector updated; `helpContent.ts` and `user-manual/index.html` don't
use the id (no change).

## P5. docker-compose

Two lines after the Resend keys. `docker compose config` exits 0 (output not printed). No Help change.

## P6. `stop.sh` and the 5099 default (SF1)

`stop.sh` takes `WEB_PORT` from the environment, else from the `WEB_PORT=` line of `.env` (only that line, with CR
and quotes stripped), else 5099. `start.sh`, `SKILL.md` and **`driver.mjs`** default to 5099.
Deviation: `driver.mjs` wasn't in the prompt's file list, but its default URL was `http://localhost:5199`, so
`driver.mjs smoke` would have missed a default `start.sh`. It now uses `SYNTHCRATE_WEB_URL`, else `WEB_PORT`, else 5099.

Manual check (each `start.sh` printed "API ready" and "Web ready", and `stop.sh` printed "stopped port 5078" and the
Vite port):

| Case | Vite port | Stopped by `stop.sh` |
|---|---|---|
| `WEB_PORT` unset, not in `.env` | 5099 | yes |
| `WEB_PORT=5097` in `.env` (line added for the test, then removed) | 5097 | yes |
| `WEB_PORT=5096` in the environment | 5096 | yes |

`bash -n` clean on both scripts. This fixes the known gap "stop.sh doesn't read .env" from
`run-report-dev-auto-signin-2026-11-29.md` (that report is left as it was). No Help change.

## P7. Playwright (SF3)

`playwright.config.ts`: `PLAYWRIGHT_BASE_URL` set → no web server; otherwise Vite on `PLAYWRIGHT_PORT` (default
5173) with `--strictPort`. `VITE_DEV_AUTO_SIGNIN` is never set. CI sets neither variable. `SKILL.md`'s e2e gotcha
describes both ways.

Results (172 tests = 86 per project; both runs against a Vite **without** `VITE_DEV_AUTO_SIGNIN`):

| Run | How | chromium-light | chromium-dark | Time |
|---|---|---|---|---|
| 1 | Vite started by hand on 5098, `PLAYWRIGHT_BASE_URL=http://localhost:5098` (no server started by the config) | 86 passed | 86 passed | 9.0 min |
| 2 | `PLAYWRIGHT_PORT=5098`, no base URL (the config starts Vite and stops it afterwards; 5098 was free after the run) | 86 passed | 86 passed | 9.2 min |

Deviation: the first try of run 2 failed before any test ran: `'pnpm' is not recognized` (the webServer command). On
this machine pnpm is reachable only through `corepack pnpm`, and the old `pnpm dev` had the same problem; it never
showed because the old config reused whatever answered on 5173. The command is now
`node node_modules/vite/bin/vite.js --port <port> --strictPort`, which needs no package manager on PATH (pnpm links
`node_modules/vite` in CI too). No spec needed fixing. The console shows SignalR "Failed to complete negotiation"
errors from the Vite log because no API runs during e2e (the specs mock `/api` with `page.route`); they're expected
and fail nothing.

Note: the projects are `chromium-light` and `chromium-dark` (the prompt said `chromium`).

## P8. Infra runbooks

Deviation from the prompt's premise: the studio credential table did **not** go with the extraction. It is still
mapped (`StudioCredentialRef`, dormant and studio-keyed, extraction 2.1 item 7) and has been named
`studio_credential_refs` since the snake_case rename (2026-11-27). The `payments` table in the next query is the one
that's gone (Payments deleted 2026-11-25). The POK runbook now has a note marking both queries stale, and the table
name is corrected. The backup runbook's R2 heading and empty-bucket sentence describe what SynthCrate stores, from
code: `audio/original/{trackId}/`, `audio/incoming/{trackId}/` (`AudioKeys`), `{userId}/{folder}/{file}`
(`GetPresignedUploadUrlQuery`), `seo/sitemaps/` (`SeoQueries`). No Help change.

## P9. AI detection local setup

New "### Local setup" in `docs/claude/backend.md` (names only, no values) and a pointer in `SKILL.md`. Line
numbers re-checked: `start.sh:63-66` (shifted one line by P6), `InfrastructureServiceExtensions.cs:166`,
`UploadCommands.cs:55`, `AiDetectionServices.cs:159-190`, `AiDetectionJobs.cs:42,48`. Added one fact the prompt
didn't list: `AiDetectionReadiness` also needs a real R2, so a key with no R2 still reads "not configured". Every
path cited is tracked (`git ls-files`). No Help change.

## Final self-check

- [x] `dotnet build -c Release` 0 warnings; `dotnet format --verify-no-changes` clean (after P2; no C# changed later).
- [x] Unit 1822, integration 344 (337 + 7 Redis), Vitest 1427 (1425 + 2 focus tests), lint 0 errors (7 existing
      warnings), `tsc -b` clean; Playwright 172/172 twice.
- [x] `git diff main --stat` touches only the files the prompt lists, plus `driver.mjs` (P6 deviation) and the
      filed prompt. Nothing in §2.
- [x] No package change (`git diff main -- '*.csproj' frontend/package.json frontend/pnpm-lock.yaml` is empty).
- [x] No secret value in the diff (the gitleaks hook passed on every commit); no log lines added; no
      `Console.WriteLine` / `console.log`.
- [x] Help: P4's tour selector changed; every other phase says "no Help change".
- [x] Decisions Log rows SF1–SF3 written (`architecture.md`).

## Findings left unfixed

- The 2nd baseline Vitest run had one failure that didn't recur in the 3rd; not identified.
- `aidetect:vendor-usage` never expires (by design; one key).
- POK runbook: both pre-check queries need rewriting when POK is reactivated (marked, not rewritten).
- Locally, main's Playwright config (before this branch) needs something listening on 5173 or `pnpm` on PATH;
  fixed here (P7), so it only matters for branches cut before this one.

## Verify commands (for Phi)

```bash
git log --oneline main..chore/small-fixes-2026-11-29
dotnet test tests/SynthCrate.IntegrationTests -c Release --filter "FullyQualifiedName~RedisAiDetectionQuotaIntegration"
cd frontend && corepack pnpm exec vitest run src/features/tracks src/features/help
bash -n .claude/skills/run-synthcrate-app/stop.sh && grep -n "5099" .claude/skills/run-synthcrate-app/*.sh
grep -n "AiDetection__ShLabs__ApiKey" docker-compose.yml
```
