# Overnight master prompt: private bucket for audio (PD4, D9, 2026-11-30)

**Requester:** Phi · **Origin:** decision PD4 (form, 2026-11-30 00:43: "a separate private bucket for audio"), recorded
in the Decisions Log by D8; risk first flagged in `run-report-risk-areas-2026-11-24.md` §3.1. Facts read by Desktop
from `main` `7f23bdf` on 2026-11-30 around 11:55. · **Mode:** fully autonomous, no user present. Never stop to ask.
A STOP skips that phase and what depends on it; record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27); D11c upload flow (staging → sniff → copy).
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and only if Phi's form answer for this
run says "run now" (sheet `2026-11-30e`). No direct push to `main`, no force-push, no `--admin`. Never write a closing
keyword followed by `#<number>` in a commit message or PR body.

**Purpose.** "Originals are never served publicly" (CLAUDE.md) becomes true by construction. Audio objects (incoming
uploads and originals) move to their own bucket, which has no public address. The app reaches it only through a
narrow `IAudioStorage` interface that **has no public-URL method**, so no code path can produce a public link to
audio. Everything else (images, sitemaps) stays in the existing public bucket.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main; git rev-parse --short origin/main      # 7f23bdf 7f23bdf (or later, if the PR 27 run merged first: then record the new head and continue)
git status --short                                                 # empty
gh pr list --state open --json number                              # 12, 13 held; 27/28 may be open or gone
```

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/private-audio-bucket` (resume the branch if it
exists, from the first unchecked phase in the run report).

### 0.3 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both
projects (`PLAYWRIGHT_PORT=5098`). Red → record and STOP the run.

### 0.4 Run report
`docs/claude/run-report-private-audio-bucket-2026-11-30.md`: checklist P1–P6 + Close.

---

## 1. Facts (live source at `7f23bdf`)
- Keys: `SynthCrate.Application/Uploads/AudioSniffer.cs`, class `AudioKeys`:
  `IncomingPrefix = "audio/incoming/"`, `OriginalPrefix = "audio/original/"`, keys built from ids only.
- Storage: one bucket. `R2Options` (`SynthCrate.Infrastructure/Services/R2Options.cs`, section `CloudflareR2`) has
  `BucketName`, `PublicUrl`, plus a separate backup bucket with **its own scoped token** (`BackupBucketName`,
  `BackupAccessKeyId`, `BackupSecretAccessKey`; the pattern to copy). `R2Service(IAmazonS3, IOptions<R2Options>)` pins
  every call to `_opts.BucketName`. Registration: `InfrastructureServiceExtensions.cs` ~147–167 (`R2Service` when
  `AccountId` is set, else `NullR2Service`; keyed `IAmazonS3` `"r2-backup"`).
- **Every audio caller** (`git grep` at `7f23bdf`; re-run it):
  | Caller | Calls on `IR2Service` |
  |---|---|
  | `Application/Uploads/UploadCommands.cs` (start + complete) | `GeneratePresignedUploadUrlAsync` (incoming key), `HeadAsync`, `ReadPrefixAsync`, `CopyAsync` (incoming → original), `DeleteAsync` |
  | `Infrastructure/Jobs/HashOriginalJob.cs` | `OpenReadAsync`, `DeleteAsync` (rejected duplicate) |
  | `IncomingAudioCleanupJob` (same file) | `ListByPrefixAsync(AudioKeys.IncomingPrefix)`, `DeleteAsync` |
  | `Infrastructure/Jobs/AiDetectionJobs.cs` (dispatcher) | `GeneratePresignedReadUrlAsync(key, ttl)`; its "not configured" guard checks `r2 is NullR2Service` |
  | `Infrastructure/Services/AiDetection/AiDetectionServices.cs` | `IR2Service` reference (check what it uses) |
- **Backups:** `R2ExportService` copies only `BucketName` to `BackupBucketName`. After the move it would silently stop
  backing up originals. P4 fixes that.
- **Orphan sweep:** `OrphanedObjectSweepJob` lists the public bucket; `StoredObjectReferenceReader` item 12 counts
  `Track.OriginalObjectKey` so the sweep never condemns an original. Keep it: in the Development fallback (§2) audio
  still lives in the public bucket.
- **Browser uploads go straight to the bucket** through the presigned PUT, so the new bucket needs a CORS policy for
  the app's origins. `docs/infra/cd.yml.inherited` ~line 324 shows the old CORS check for the public bucket.
- Local run: `.claude/skills/run-synthcrate-app/start.sh` exports `CloudflareR2__*` from `R2_*` in `.env`;
  `docker-compose.yml` passes `CloudflareR2__*` (lines ~171–178).

## 2. Decisions
- **Made:** PD4 (Phi, 2026-11-30): a separate private bucket for audio.
- **From Phi's form answer (sheet `2026-11-30e`):** outside Development and Testing, the app **refuses to start** when R2
  is configured but `CloudflareR2:AudioBucketName` is empty, if Phi chose that. If Phi chose "warn only", log one
  Warning at startup instead. Read the answer in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`.
- **Taken by this run (record as Decisions Log rows, "Claude Code (private audio bucket, design choice)"):**
  - **PB1** In Development and Testing, an empty `AudioBucketName` falls back to the public bucket, with one Warning per
    process ("audio is stored in the public bucket; set CloudflareR2:AudioBucketName"). Local work keeps working
    before Phi creates the bucket.
  - **PB2** The audio bucket uses its own scoped token (`AudioAccessKeyId`, `AudioSecretAccessKey`) when set, else the
    primary credentials (the token must then have access to both buckets). Same reasoning as the backup token.
  - **PB3** Backups cover the audio bucket, under the prefix `audio-bucket/` in the backup bucket.
- **Open (not this run's):** creating the bucket, its CORS policy and its token in Cloudflare (Phi; P5 writes the
  runbook). Moving existing objects: none needed (nothing deployed). Local test uploads made before the bucket is set
  stay in the public dev bucket and become unreadable once it's set; that's acceptable for dev data. Say so in the
  runbook.

## 3. Do not touch
| What | Why |
|---|---|
| Image, profile and sitemap storage (`IR2Service` for non-audio) | Out of scope; stays public. |
| `AudioKeys` key shapes, D11c flow, `Track` columns | Keys stay the same; only the bucket changes. No migration. |
| `main` directly, force-push, PRs 12/13/27/28 | README rule 10; other runs own them. |
| `chore/extraction`, `c2508a9`, CD, dormant modules | Standing rules. |
| `.env`, Vault, secrets | Names only; never values. |
| No new packages | `AWSSDK.S3` already does everything here. |

## 4. Constraints (restated)
No new packages. RTK Query, no `useEffect` for data fetching (no frontend change expected); TypeScript strict, no `any`.
Explicit C# types; MediatR + FluentValidation, a validator on every endpoint (no endpoint changes expected);
`.RequireAuthorization` on every endpoint; `OwnershipGuard` + 404 tests stay as they are (upload routes keep
`CatalogOwnershipGuard`). Never log PII, keys, bucket names with credentials, or presigned URLs; Serilog only. Tests
ship with every change; build and test after each phase.

---

## P1. Options and the `IAudioStorage` port
- `R2Options`: add `AudioBucketName`, `AudioAccessKeyId`, `AudioSecretAccessKey` (empty defaults; XML docs in the same
  voice as the backup fields). `appsettings.json`: empty values only.
- `SynthCrate.Domain/Interfaces/IAudioStorage.cs`: exactly the operations the callers in §1 use:
  `GeneratePresignedUploadUrlAsync(key, contentType, ct)` (returns the upload URL only), `GeneratePresignedReadUrlAsync(key, ttl, ct)`,
  `HeadAsync`, `ReadPrefixAsync`, `CopyAsync`, `OpenReadAsync`, `DeleteAsync`, `ListByPrefixAsync`, and a `bool IsConfigured`.
  **No method returns or builds a public URL.** XML doc says why.
- `SynthCrate.Infrastructure/Services/R2AudioStorage.cs`: implements it by composing an `R2Service` built with
  options whose `BucketName` is the audio bucket and `PublicUrl` empty (so even an accidental `GetPublicUrl` couldn't
  point at a public address; it isn't reachable through the interface anyway). `NullAudioStorage` when R2 isn't
  configured (`IsConfigured = false`, every call throws "Cloudflare R2 is not configured." like `NullR2Service`).
- Registration in `InfrastructureServiceExtensions.cs` next to `R2Service`: the audio `IAmazonS3` is keyed
  `"r2-audio"`, built from the audio token (PB2). Bucket choice: `AudioBucketName` if set; else, in Development or
  Testing, the primary bucket with the PB1 Warning; else the §2 form rule (refuse to start, or warn).
- **Tests (unit):** registration matrix: {R2 unconfigured, configured+audio set, configured+audio empty} ×
  {Development, Testing, Production}: the right implementation, bucket and credentials, the Warning, and the startup
  refusal (or warning) per the form answer. A reflection test that `IAudioStorage` has no member whose name contains
  `Public`.
- **Help:** no Help change (no user surface). **Benchmark:** AWS and Cloudflare both recommend private buckets with
  presigned access for user uploads; R2 presigned URLs only work on the S3 API endpoint, never a custom domain.
- Commit: `feat(uploads): private audio storage port and options`.

## P2. Move every audio caller to `IAudioStorage`
Change each caller in §1 from `IR2Service` to `IAudioStorage` for audio calls only (a class that also handles
non-audio objects keeps `IR2Service` for those). The AI-detection dispatcher's "not configured" guard becomes
`!audio.IsConfigured` instead of `r2 is NullR2Service`. Update the unit and integration tests that substitute
`IR2Service` for these classes to substitute `IAudioStorage` the same way.
- **Tests:** existing upload, hash, cleanup and AI-detection tests green with the new port; one integration test per
  caller proving it calls `IAudioStorage` and never `IR2Service` for an `audio/` key (a strict substitute for
  `IR2Service` that fails on any `audio/` key).
- **Help:** no Help change. Commit: `refactor(uploads): audio callers use the private audio storage`.

## P3. Guard rails
- `R2Service`: any call with a key starting `audio/` logs one Warning (`"audio key on the public bucket"`, key prefix
  only) **unless** the PB1 Development fallback is active. Never throw (the fallback shares the bucket).
- **Tests:** the warning fires for an `audio/` key in Production config and stays silent under the fallback.
- **Help:** no Help change. Commit: `feat(storage): warn when audio keys reach the public bucket`.

## P4. Backups cover the audio bucket (PB3)
`R2ExportService.RunAsync`: after the primary pass, when `AudioBucketName` is set and differs from `BucketName`, run
the same list → needs-copy → download-then-upload loop over the audio bucket (downloading through the audio client,
uploading through the backup client), writing to `audio-bucket/<key>` in the backup bucket. Same per-object failure
handling, one combined result. Update `R2ExportResult` if it needs per-bucket counts; keep the job's one log line.
- **Tests:** unit with substituted S3 clients: both passes run; the audio pass is skipped when the bucket is unset or
  equal to the primary; destination keys carry the prefix; one failure doesn't stop the run.
- **Help:** no Help change. Commit: `feat(backup): include the private audio bucket in the daily export`.

## P5. Local wiring and the runbook
- `.env.example`: empty `R2_AUDIO_BUCKET_NAME=`, `R2_AUDIO_ACCESS_KEY_ID=`, `R2_AUDIO_SECRET_ACCESS_KEY=` with one comment.
- `start.sh`: export `CloudflareR2__AudioBucketName/AudioAccessKeyId/AudioSecretAccessKey` from them (never echo).
- `docker-compose.yml`: pass the same three, `${VAR:-}` style, next to the other `CloudflareR2__*` lines.
- New `docs/infra/private-audio-bucket.md` (Phi's steps, names only): create the bucket in the same account; **no
  custom domain, `r2.dev` disabled**; a CORS policy allowing `PUT` (and `GET`/`HEAD` only if needed) from the app's
  origins with the `Content-Type` header; an R2 API token scoped to this bucket (Object Read & Write); set the three
  variables; what changes for local dev uploads made before (§2). Link it from `docs/infra/backup-dr-runbook.md`'s R2
  section and from `docs/claude/backend.md`'s uploads section.
- **Help:** no Help change (operator docs). Commit: `docs(infra): private audio bucket setup`.

## P6. Decisions Log, specs, module map
- Decisions Log rows PB1–PB3 and the form's startup rule (dated 2026-11-30); mark the risk-areas "originals share the
  public bucket" item resolved in code (bucket creation pending Phi).
- Feature Module Map (Uploads row): `IAudioStorage`, `R2AudioStorage`.
- `CLAUDE.md` "Never" list: add "use `IR2Service` for audio objects; audio goes through `IAudioStorage`".
- Commit: `docs(uploads): record the private audio bucket design`.

---

## 5. Do not build blind
- Signed, time-limited **streaming** URLs for renditions and previews: belongs to the audio worker (F12), not here.
- Per-object encryption keys: not needed for R2 at rest (encrypted by default); list as a note only.

## 6. Close
1. Self-check:
   - [ ] Full checks green (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright both projects).
   - [ ] `git grep -n "audio/" -- 'SynthCrate.*/*.cs'` shows audio keys handled only through `IAudioStorage` (and the P3 guard).
   - [ ] `IAudioStorage` has no public-URL member; the reflection test passes.
   - [ ] No secret value anywhere; `.env.example` and compose carry names only.
   - [ ] Help: "no Help change" recorded for every phase (no user-visible change).
2. Move this prompt to `docs/claude/overnight-prompt-private-audio-bucket-2026-11-30.md` with the run report; push
   `feat/private-audio-bucket`; open the PR (body: summary, the runbook link, "bucket creation pending Phi"); merge on
   green per README rule 10, only if the form said "run now".
3. Refresh the handoff (new block, real time) and append `claude-shared\log.md` lines. In the handoff, list Phi's
   Cloudflare steps from the runbook as a "needs Phi" item.
