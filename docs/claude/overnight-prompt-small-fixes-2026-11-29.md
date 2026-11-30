# Overnight master prompt: small fixes batch (D3, 2026-11-29)

**Requester:** Phi · **Origin:** Desktop task queue `claude-shared\handoffs\desktop-queue-2026-11-29.md`, item D3
(items 1–9). Facts gathered by Desktop from live source at app `main` `8b5d0de`, 2026-11-29 19:40–19:55. ·
**Mode:** fully autonomous, no user present. Never stop to ask. Take the most reasonable reading, record it in the
run report, and continue. STOP only where a rule below says STOP; a STOP in one phase skips that phase only, unless
it says "STOP the run".
**Assumed (decided, don't reopen):** global catalog + ownership guards (Decisions Log 2026-11-24); non-tenant
`DeletedAt` filter (2026-11-27). Nothing in this run touches either.
**Run order:** this prompt runs **first**, then `desktop-prompt-dependabot-triage-2026-11-29.md`
(`desktop-note-for-code-run-order-2026-11-29.md`). The two are independent: both branch from `main` `8b5d0de`.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
Run in `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`:
```bash
git rev-parse --short main                 # 8b5d0de
git rev-list --count origin/main..main     # 30
git status --short                         # empty (expected)
git branch --list chore/small-fixes-2026-11-29   # empty, or resume (0.2)
```
Expected from the newest handoff (`claude-shared\handoffs\handoff-2026-11-29.md`, refreshed 18:30, plus
`code-report-cleanup-2026-11-29.md` 19:29): `main` = `8b5d0de`, 30 ahead of `origin/main`, nothing pushed, working
tree clean. If `main` moved, or the tree has changes outside `docs/`, write it in the run report and STOP the run.

### 0.2 Git
```bash
git status --short
# non-empty and only docs/ → commit "chore: checkpoint before small fixes" (never stash)
git checkout main
git branch --list chore/small-fixes-2026-11-29 | grep -q . && git checkout chore/small-fixes-2026-11-29 \
  || git checkout -b chore/small-fixes-2026-11-29
```
If the branch exists, resume from the first unchecked phase in the run report. One branch, one commit per phase.
Never push, merge, open a PR or deploy.

### 0.3 Baseline (record before changing anything; if anything is red, record it and STOP the run)
```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test
```
Playwright baseline is taken in P7 (it needs the port fix first).

### 0.4 Run report
Create `docs/claude/run-report-small-fixes-2026-11-29.md`: progress checklist P1–P9 + Close, baseline counts, a
section per phase. Update it after every phase.

---

## 1. Decisions

### 1.1 Already made (follow; don't re-decide)
| Decision | Source |
|---|---|
| Global catalog + ownership guards | Decisions Log 2026-11-24 |
| Dormant code is kept, never deleted (Billing, PromoCodes, Referrals, payment plumbing) | CLAUDE.md, extraction decisions |
| AI detection: real SH Labs only outside `Testing`; `FakeAiMusicDetector` stays `Testing`-only | AI-detection run, AD1/AD3 (Decisions Log 2026-11-28); Phi's D4 question is open |
| No secrets in source: environment or Vault only | CLAUDE.md rule 4 |
| Local ports on this machine: MySQL 3307, Redis 6380, API 5078, Vite 5099 (Windows reserves 5174–5273) | `handoff-2026-11-29.md` §3 |

### 1.2 Taken by this run (record each as a Decisions Log row, dated 2026-11-29, "Claude Code (small-fixes, prompt design choice)")
- **SF1** The run skill's default Vite port becomes **5099** in `start.sh`, `stop.sh` and `SKILL.md` (today 5199,
  inside the Windows-reserved 5174–5273 range on this machine). `WEB_PORT` still overrides it.
- **SF2** The Redis quota integration test uses a throwaway Redis container started with Testcontainers' generic
  `ContainerBuilder` (the `Testcontainers` 4.17.0 core package is already in the integration project's restore graph
  through `Testcontainers.MySql`). No package added; record that the test relies on a transitive package.
- **SF3** `playwright.config.ts`: when `PLAYWRIGHT_BASE_URL` is set, Playwright starts no web server; otherwise the
  started server's port comes from `PLAYWRIGHT_PORT` (default 5173). CI behaviour is unchanged.

### 1.3 Open (not this run's to decide; mention only if a phase depends on it)
- D4 "local AI detection" question (Phi). This run only documents current behaviour (P9).
- O1–O8 (AI detection), F1–F20: placeholders stay.

---

## 2. Do not touch (with reasons)
| Path / area | Reason |
|---|---|
| `git push`, merges, PRs, deploys | Phi reviews `main` first. |
| `chore/extraction`, commit `c2508a9` | The repo is public; they carry the template's history. Never push or reference them. |
| CD (`docs/infra/cd.yml.inherited`) | Stays disabled. |
| Dormant modules: Billing and Subscriptions, PromoCodes, Referrals, payment plumbing; `pendingReferralCode` | Dormant by decision; `pendingReferralCode` is a Phi decision (TODO §0). |
| `SynthCrate.Infrastructure/Services/AiDetection/AiDetectionServices.cs` registration (`AddAiDetection`) | D4 question is Phi's. Tests may *use* the quota class; don't change wiring. |
| `.csproj`, `package.json`, lockfiles | No package changes (SF2 uses what's restored). |
| `.env`, Vault, any secret value | Never read or print values. Names only. |
| `.github/workflows/*` | Not needed: the Redis test brings its own container; CI's Docker-capable ubuntu runner runs it. |
| Historical run reports and prompts in `docs/claude/` | Records of what happened; don't rewrite them for the tour-id rename. |
| Merged migrations | Never edit one; none needed. |

---

## 3. Constraints (restated every time)
- No new npm or NuGet packages; if a fix seems to need one, flag it in the run report and skip that item.
- RTK Query for all data; no `useEffect` for data fetching (approved exceptions: none in this run).
- TypeScript strict, no `any`. Explicit C# types; no `var` for non-obvious types.
- MediatR + FluentValidation, no logic in endpoints, a validator on every endpoint (no endpoint changes in this run).
- Every endpoint `.RequireAuthorization("<Policy>")`; a new anonymous endpoint adds an AllowAnonymous row (none here).
- `OwnershipGuard` plus the 404 integration test on owned writes and non-public reads (none touched here).
- Never log PII; no IPs in clear; no secrets in source; Serilog structured logs only.
- Tests ship with every change. Build and run the relevant tests after each phase; never stack a phase on red.

---

## P1. Delete the unused `TemplateRenderer` (item 1)
**File:** `SynthCrate.Infrastructure/Services/MailKit/TemplateRenderer.cs` (`internal static class TemplateRenderer`,
line 5). `git grep -n TemplateRenderer` at `8b5d0de` finds only that file and two run-report mentions
(`run-report-tattoo-remnant-removal-2026-11-28.md:298`, `:397`): no caller, no DI registration (static), no test.
**Do:** re-run `git grep -n "TemplateRenderer"` excluding `docs/`; if anything outside `docs/` references it, STOP this
phase and report. Otherwise delete the file. Keep `EmailRenderer.cs`.
**Tests:** build + unit + integration green (no new test: deletion of dead code; the build proves no caller).
**Help:** no Help change (no user surface). **Benchmark:** none (dead-code removal).
**Commit:** `chore(mailkit): delete the unused TemplateRenderer`

## P2. Redis quota integration test for AI detection (item 2)
**Why:** `run-report-ai-detection-2026-11-28.md` lines 115 and 383: `RedisAiDetectionQuota` is unit-tested against a
dictionary-backed fake `IDatabase` only; no real Redis in the suite or CI.
**Current code** (`SynthCrate.Infrastructure/Services/AiDetection/AiDetectionServices.cs:72-79`):
```csharp
public sealed class RedisAiDetectionQuota(IConnectionMultiplexer redis) : IAiDetectionQuota
{
    internal const string PauseKey = "aidetect:pause-until";
    internal const string VendorUsageKey = "aidetect:vendor-usage";

    internal static string MinuteKey(DateTime now) => $"aidetect:min:{now:yyyyMMddHHmm}";
    internal static string DayKey(DateTime now) => $"aidetect:day:{now:yyyyMMdd}";
    internal static string MonthKey(DateTime now) => $"aidetect:month:{now:yyyyMM}";
```
Interface (`SynthCrate.Application/AiDetection/AiScanRequests.cs:12-23`): `TryReserveAsync(limits, now, ct)`,
`PauseUntilAsync(until, now, ct)`, `RecordVendorUsageAsync(remainingDaily, remainingMonthly, ct)`,
`GetSnapshotAsync(now, ct)`.
**Do (SF2):** add `tests/SynthCrate.IntegrationTests/Infrastructure/RedisAiDetectionQuotaIntegrationTests.cs` with an
`IAsyncLifetime` fixture that starts `redis:7-alpine` (same image as `docker-compose.yml`) via
`new ContainerBuilder().WithImage("redis:7-alpine").WithPortBinding(6379, true).WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(6379))`,
connects a real `ConnectionMultiplexer`, and disposes both. If `internal` members aren't visible to the integration
project, test only through the interface (don't add `InternalsVisibleTo` unless one already exists for this project;
check `SynthCrate.Infrastructure.csproj`).
Tests (names `Method_Scenario_Expected`, Arrange/Act/Assert):
1. per-minute limit: N reservations succeed, N+1 fails, the next minute succeeds;
2. per-day and per-month limits reached independently;
3. a refused reservation does not consume the counter (matches the unit test's "rollback" case);
4. `PauseUntilAsync` makes `TryReserveAsync` false until the time passes; the snapshot reports it;
5. keys get a TTL (`KeyTimeToLiveAsync` not null) so they never live forever;
6. `RecordVendorUsageAsync` values appear in `GetSnapshotAsync`.
Use explicit `DateTime` values (UTC) passed as `now`; no `Thread.Sleep`.
If Docker can't start the container locally, record it and STOP this phase (don't fake it).
**Tests:** this is the test. Integration suite green.
**Help:** no Help change. **Benchmark:** none (test coverage).
**Commit:** `test(ai-detection): exercise the Redis quota store against a real Redis`

## P3. Focus return on `AiGeneratorsAdminPage` (item 3, accessibility)
**Why:** `run-report-ai-detection-2026-11-28.md:385`: this page uses the controlled-`AlertDialog` pattern that lost
focus on close; the AI detection page was fixed, this one wasn't.
**Current code** (`frontend/src/features/tracks/components/AiGeneratorsAdminPage.tsx`):
- line 94: `onClick={() => setPending(g)}` opens the "Remove from list" dialog at line 122
  (`<AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>`);
- line 180: the wording form's `onSubmit` calls `setConfirmOpen(true)`, opening the dialog at line 192
  (`<AlertDialog open={confirmOpen} onOpenChange={setConfirmOpen}>`).
**Pattern to copy** (`AiDetectionAdminPage.tsx:167-174` and `:331`):
```tsx
// These dialogs open from row buttons, not an AlertDialogTrigger, so Radix has no trigger to return focus to on close.
const openerRef = useRef<HTMLElement | null>(null);
function openAction(action: PendingAction, opener: HTMLElement) { openerRef.current = opener; setPending(action); }
...
<AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); openerRef.current?.focus(); }}>
```
**Do:** apply it to both dialogs (record the clicked button for the row dialog; the submit button, from
`e.nativeEvent.submitter` or a ref, for the wording dialog). No visual change.
**Tests:** Vitest in `frontend/src/features/tracks/__tests__/` (follow the AI detection page's focus test if one
exists): open each dialog, cancel → focus is back on the opener; confirm → focus is back on the opener (or on the
row's replacement control if the row re-renders; assert it's not `document.body`).
**Help:** no Help change (no visible change). **Benchmark:** WCAG 2.1 SC 2.4.3 Focus Order, same as the
risk-areas a11y audit.
**Commit:** `fix(tracks): return focus to the opener when the AI generator dialogs close`

## P4. Rename the `creator-portfolio-nav` tour id (item 4)
**Why:** the nav item is "My profile"; the id kept the template's name (`run-report-browse-and-template-removal-2026-11-28.md:264-265`).
**Current references** (`git grep` at `8b5d0de`, outside `docs/`):
- `frontend/src/layouts/artistNavSections.tsx:27` `tourId: tour("creator-portfolio-nav")`
- `frontend/src/features/help/tours/creatorTour.ts:8` `targetSelector: '[data-tour="creator-portfolio-nav"]'`
- `frontend/src/features/help/__tests__/creatorTour.test.ts:8`
- `frontend/src/features/help/__tests__/useOnboardingTour.test.tsx:55`
**Do:** rename to `creator-profile-nav` in those four places. Check that `tour()` doesn't derive storage keys from the
id (if a "seen" flag is keyed by step id, note it in the report: a renamed id may re-show one step once; acceptable).
Leave historical docs alone.
**Tests:** the two tests updated; full Vitest green; Playwright creator-tour spec, if any, green in P7.
**Help sync (exact):** `helpContent.ts`: no change (no article text mentions the id). `user-manual/index.html`: no
change (no anchor uses it). Tours: `creatorTour.ts` step 1 selector updated (above); step text unchanged.
**Benchmark:** none (internal identifier).
**Commit:** `refactor(help): rename the creator profile tour id`

## P5. docker-compose passes the SH Labs key through (item 5)
**Current** (`docker-compose.yml`, `api` service `environment:`, lines ~179-181):
```yaml
      Resend__ApiKey: ${RESEND_API_KEY:-}
      Resend__FromAddress: ${RESEND_FROM_ADDRESS:-}
      Resend__FromName: ${RESEND_FROM_NAME:-SynthCrate}
```
`.env.example:46` already has `SHLABS_API_KEY=`; `start.sh:65` maps it to `AiDetection__ShLabs__ApiKey` for the host
run. The container never gets it.
**Do:** add after the Resend lines, with a one-line comment:
```yaml
      # SH Labs AI detection (AI-detection run, 2026-11-28). Value from .env or the environment, never this file.
      AiDetection__ShLabs__ApiKey: ${SHLABS_API_KEY:-}
```
**Tests:** `docker compose config >/dev/null` succeeds with the generated `.env` (don't print the output: it would
show values). `git diff docker-compose.yml` shows the two lines only.
**Help:** no Help change. **Benchmark:** twelve-factor config; same pattern as every other key in this file.
**Commit:** `chore(infra): pass the SH Labs key to the containerised API`

## P6. `stop.sh` reads `.env`; default Vite port 5099 (item 6, SF1)
**Current** (`.claude/skills/run-synthcrate-app/stop.sh`):
```bash
WEB_PORT="${WEB_PORT:-5199}"
```
`start.sh:41-42` does `set -a; . ./.env; set +a` then `WEB_PORT="${WEB_PORT:-5199}"`.
**Do:**
- `stop.sh`: before the default, load `WEB_PORT` from `.env` only if it isn't already set in the environment and
  `.env` exists. Read just that line (e.g. `grep -E '^WEB_PORT=' .env | tail -1 | cut -d= -f2-`), so `stop.sh`
  never sources secrets it doesn't need. Default 5099.
- `start.sh:42` and header comment line 3: default 5099.
- `SKILL.md` lines 7, 26, 36, 64, 65, 86, 88, 106: 5199 → 5099 where it's the default; drop the "use WEB_PORT=5099"
  workaround wording at 26 and 86 (it's now the default) but keep the explanation of the reserved range.
- `run-report-dev-auto-signin-2026-11-29.md` known gap "stop.sh doesn't read .env": leave the old report; record the
  fix in this run's report.
**Tests:** `bash -n` on both scripts. Manual: `bash start.sh` then `bash stop.sh` stops the Vite it started, with
`WEB_PORT` unset, set in `.env`, and set in the environment. Record the three results.
**Help:** no Help change (dev tooling). **Benchmark:** none.
**Commit:** `chore(dev): stop.sh reads WEB_PORT from .env; default Vite port 5099`

## P7. Playwright e2e against a Vite without the dev sign-in flag (item 7, SF3)
**Why:** `run-report-dev-auto-signin-2026-11-29.md` known gaps: the e2e specs expect to start signed out, so they must
not run against the auto-signed-in dev server. `SKILL.md:89-91` says to start a second Vite on 5098 without the flag.
**Current** (`frontend/playwright.config.ts`): `baseURL: process.env.PLAYWRIGHT_BASE_URL ?? "http://localhost:5173"`
(line 21); `webServer: { command: "pnpm dev", url: "http://localhost:5173", reuseExistingServer: !process.env.CI, ... }`
(lines 49-56). On this machine 5173 belongs to another app (`start.sh:81`), so a local run with no
`PLAYWRIGHT_BASE_URL` reuses a foreign server.
**Do (SF3):**
- `const port = Number(process.env.PLAYWRIGHT_PORT ?? 5173)`; `baseURL` = `PLAYWRIGHT_BASE_URL ?? http://localhost:${port}`;
  `webServer` = `undefined` when `PLAYWRIGHT_BASE_URL` is set, else `{ command: \`pnpm exec vite --port ${port} --strictPort\`, url: \`http://localhost:${port}\`, ... }`
  with the other options unchanged. Never pass `VITE_DEV_AUTO_SIGNIN` from the config. CI sets neither variable, so
  CI still starts Vite on 5173.
- Run the full suite locally against a Vite started **without** the flag:
  `cd frontend && corepack pnpm exec vite --port 5098 --strictPort` (background), then
  `PLAYWRIGHT_BASE_URL=http://localhost:5098 corepack pnpm exec playwright test`. Then once more with
  `PLAYWRIGHT_PORT=5098` and no base URL (config starts the server). Record pass/fail counts per project
  (`chromium`, `chromium-dark`) for both runs.
- A failing spec: fix it only if the failure is clearly caused by test setup (port, base URL, leftover sign-in state);
  anything else goes in the report as a finding, unfixed.
- `SKILL.md` e2e gotcha (lines 89-92): describe both ways (base URL with a second Vite, or `PLAYWRIGHT_PORT`).
**Tests:** this is the test run. `tsc -b` covers the config.
**Help:** no Help change. **Benchmark:** none.
**Commit:** `test(e2e): never reuse a foreign dev server; run against a Vite without dev sign-in`

## P8. Stale template text in infra runbooks (item 8)
**Current** (checked at `8b5d0de`):
- `docs/infra/pok-go-live-runbook.md:59`: `FROM StudioCredentialRefs` (the studio table went with the tenancy
  extraction; POK is dormant).
- `docs/infra/backup-dr-runbook.md:27`: `### Cloudflare R2 (portfolio images, consent-form PDFs, other uploads)`;
  `:70`: "…studio/client has uploaded a portfolio image or signed a consent form in production yet)".
**Do:** read each section around those lines. For the POK runbook (dormant module), keep the runbook but mark the
query stale: replace the table name with a sentence that the studio credential table no longer exists and the
query must be rewritten when POK is reactivated (don't invent a new table name; check
`SynthCrate.Infrastructure/Persistence` for any POK credential entity and name it only if it exists). For the backup
runbook: rewrite line 27's heading to what R2 holds now (check `AudioKeys` and the image prefixes in code: audio
originals under `audio/original/`, staging under `audio/incoming/`, profile images), and rewrite line 70's sentence
to SynthCrate terms (no production deployment exists yet). Facts from code only.
**Tests:** `git diff --stat` shows only the two runbooks. Markdown renders (no broken tables).
**Help:** no Help change (internal docs). **Benchmark:** none.
**Commit:** `docs(infra): remove tattoo-studio leftovers from the POK and backup runbooks`

## P9. Local setup for AI detection (item 9)
**Where:** `docs/claude/backend.md`, inside the existing "## AI detection pipeline (2026-11-28)" section (line 217),
a new "### Local setup" subsection; and one line in `SKILL.md` pointing to it (SKILL.md:94 already summarises).
**Facts to write (names only, never values):**
| `.env` variable (host run) | Mapped by `start.sh` to | Without it |
|---|---|---|
| `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_BUCKET_NAME`, `R2_PUBLIC_URL` | `CloudflareR2__*` (`start.sh:62-64`) | `NullR2Service` is registered (`InfrastructureServiceExtensions.cs:166`); the upload command's presign (`UploadCommands.cs:55`) throws "Cloudflare R2 is not configured.", so the upload fails before any scan is queued |
| `SHLABS_API_KEY` | `AiDetection__ShLabs__ApiKey` (`start.sh:65`; containers: P5) | `NotConfiguredAiMusicDetector`; scans stay `Pending` |
- Detector choice (`AiDetectionServices.cs:160-181`): `Testing` → fake; any other environment with a key → SH Labs;
  otherwise not configured. Development never gets the fake (deliberate; D4 question open).
- The log line (`AiDetectionJobs.cs:46-48`), every minute while unconfigured:
  `AiDetectionDispatchJob: not configured, {Pending} pending` (and `AiDetectionDispatchJob: disabled` when
  `AiDetection:Enabled` is false).
- Free plan limits are configuration (`AiDetection:Limits`, O1); each scan sends SH Labs a presigned link to the
  original, which Legal must review before launch (O2).
Re-verify every line number at run time; update the table if code moved.
**Tests:** none (docs). Links and paths in the section resolve (`git ls-files` each path).
**Help:** no Help change (developer docs only). **Benchmark:** none.
**Commit:** `docs(ai-detection): local setup notes for R2 and the SH Labs key`

---

## 4. Do not build blind (specified, explicitly not built)
- **Development-only fake detector** (D4 question). If Phi chooses option (b): a setting
  `AiDetection:UseFakeDetectorInDevelopment` (default false) honoured only when `IHostEnvironment.IsDevelopment()`;
  startup refuses it in any other environment (throws); a Warning log once per process; the admin page shows "Fake
  detector" in the status card; tests for each environment. Not built here.
- **Private bucket for originals** (D4 item 3). Not built here.

---

## 5. Close

### 5.1 Final self-check (tick in the run report)
- [ ] `dotnet build -c Release` clean, no new warnings by code; `dotnet format --verify-no-changes` clean.
- [ ] Unit, integration (incl. the new Redis test), Vitest, lint (0 errors), `tsc -b` green; Playwright counts recorded.
- [ ] `git diff main --stat` touches only: the deleted `TemplateRenderer.cs`, the new Redis test, `AiGeneratorsAdminPage.tsx`
      + its test, the four tour-id files, `docker-compose.yml`, the three run-skill files, `playwright.config.ts`,
      the two runbooks, `backend.md`, `architecture.md`, the run report. Nothing in §2.
- [ ] No package change (`git diff main -- '*.csproj' frontend/package.json frontend/pnpm-lock.yaml` empty).
- [ ] No secret value anywhere in the diff; no PII in logs; no `Console.WriteLine` / `console.log` added.
- [ ] Help: P4's tour change made; every other phase says "no Help change" in the report.
- [ ] Decisions Log rows SF1–SF3 written.

### 5.2 Deliverables
1. Commits on `chore/small-fixes-2026-11-29` (messages per phase above), plus
   `docs(small-fixes): decisions, run report` for the Decisions Log rows and the report.
2. `docs/claude/architecture.md` Decisions Log: SF1, SF2, SF3 (2026-11-29, "Claude Code (small-fixes, prompt design
   choice)", with the reason given in §1.2).
3. `docs/claude/run-report-small-fixes-2026-11-29.md`: per phase what changed, tests and counts vs baseline,
   deviations, Playwright results, findings left unfixed, verify commands.
4. Move this prompt to `docs/claude/overnight-prompt-small-fixes-2026-11-29.md` (same content) in the first commit.
5. Then continue with `desktop-prompt-dependabot-triage-2026-11-29.md` (run order note). Refresh
   `claude-shared\handoffs\handoff-2026-11-29.md` once, at the end of **both** runs, and append `log.md` lines.

### 5.3 Verify commands (for Phi)
```bash
git log --oneline main..chore/small-fixes-2026-11-29
dotnet test tests/SynthCrate.IntegrationTests -c Release --filter "FullyQualifiedName~RedisAiDetectionQuotaIntegration"
cd frontend && corepack pnpm exec vitest run src/features/tracks src/features/help
bash -n .claude/skills/run-synthcrate-app/stop.sh && grep -n "5099" .claude/skills/run-synthcrate-app/*.sh
grep -n "AiDetection__ShLabs__ApiKey" docker-compose.yml
```
