# Run report: private bucket for audio (PD4, D9, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-private-audio-bucket-2026-11-30.md` (Desktop's D9). Phi's form answers (sheet
`2026-11-30e`, 12:04): **PD20 refuse to start** outside Development/Testing without `CloudflareR2:AudioBucketName`;
**PD21 run now**, merge on green. Run by Claude Code on 2026-11-30, about 12:25–13:15 (Europe/Paris), autonomously,
second of three runs (after D12, before D10). Branch `feat/private-audio-bucket`.

**Result:** audio objects (upload staging and originals) go only through a new `IAudioStorage` port on a private
bucket. The port has no public-URL member, so "originals are never served publicly" holds by construction. Backups
cover the new bucket. **Creating the bucket, its CORS policy and its token is Phi's** (runbook below).

## Checklist

- [x] 0.1 Live state: `main` = `origin/main` = `7f23bdf` when work started; rebased onto `80e7a91` (PR 27 merged by
      D12) and then onto `bb929a3` (the D12 docs merge, PR 30) before pushing; one Decisions Log conflict (both sides
      appended rows), resolved by keeping both; tree clean; open PRs 12, 13, 28
- [x] 0.2 Branch `feat/private-audio-bucket`
- [x] 0.3 Baseline (see Deviations 1)
- [x] P1 Options and the `IAudioStorage` port
- [x] P2 Every audio caller moved to `IAudioStorage`
- [x] P3 Guard rail on the public bucket
- [x] P4 Backups cover the audio bucket (PB3)
- [x] P5 Local wiring and the runbook
- [x] P6 Decisions Log, module map, CLAUDE.md
- [x] Close: checks green, prompt filed, this report, PR

## What was built

| Phase | Commit | What |
|---|---|---|
| P1 | `feat(uploads): private audio storage port and options` | `R2Options.AudioBucketName/AudioAccessKeyId/AudioSecretAccessKey`; `Domain/Interfaces/IAudioStorage.cs` (8 operations + `IsConfigured`, no public URL); `R2AudioStorage` (composes an `R2Service` on the audio bucket with an empty public URL, keyed S3 client `r2-audio`); `NullAudioStorage`; `Extensions/AudioStorageRegistration.cs` (`AddAudioStorage`, called in `Program.cs` after `AddInfrastructure`); empty settings in `appsettings.json` |
| P2 | `refactor(uploads): audio callers use the private audio storage` | `StartOriginalUploadHandler`, `CompleteOriginalUploadHandler`, `HashOriginalJob`, `IncomingAudioCleanupJob`, `AiDetectionDispatchJob` (guard `!audio.IsConfigured`), `AiDetectionReadiness` |
| P3 | `feat(storage): warn when audio keys reach the public bucket` | `PublicBucketAudioGuard`; `R2Service` takes it as an optional dependency and checks every key/prefix it is given (13 sites) |
| P4 | `feat(backup): include the private audio bucket in the daily export` | `R2ExportService` second pass into `audio-bucket/<key>`; optional keyed `r2-audio` client; per-pass "all failed" throw |
| P5 | `docs(infra): private audio bucket setup` | `docs/infra/private-audio-bucket.md`; `R2_AUDIO_*` in `.env.example`, `start.sh`, `docker-compose.yml`; links from `backup-dr-runbook.md`, `secrets-rotation-runbook.md` (new row) and `backend.md` |
| P6 | `docs(uploads): record the private audio bucket design` | Decisions Log PD20, PD21, "PD4 built", PB1–PB3; module map (Uploads); CLAUDE.md "Never" line; risk-areas item marked resolved in code |

### Registration rule (`AudioStorageRegistration.ResolvePlacement`)

| R2 configured? | `AudioBucketName` | Development / Testing | Any other environment |
|---|---|---|---|
| no | any | `NullAudioStorage` | `NullAudioStorage` |
| yes | set, ≠ `BucketName` | private bucket | private bucket |
| yes | empty, or = `BucketName` (case-insensitive) | public bucket + one Warning (PB1) | **refuses to start** (PD20) |

Credentials (PB2): both audio halves set → the audio token; neither → the primary token; one half only →
refuses to start in every environment.

## Tests

| Suite | Before (`main`) | After | New |
|---|---|---|---|
| Unit | 1822 | **1866** | `AudioStorageRegistrationTests` (env × config matrix, refusal, message has no bucket/credential, token choice, half token, **no member named `*Public*`**, null storage), `PrivateAudioCallersTests` (each caller's constructor takes `IAudioStorage` and not `IR2Service`; readiness), `PublicBucketAudioGuardTests` (warning with prefix only, all 11 key-taking calls guarded, silent under the fallback and for non-audio keys, DI injects the guard), `R2ExportServiceAudioBucketTests` (both passes, prefix, skip rules, one failure, per-pass systemic throw, DI with and without `r2-audio`) |
| Integration | 344 | **345** | `TheUploadRoutes_UseOnlyThePrivateAudioStorage_AndNeverThePublicBucket`; every upload-route test now runs with a strict public bucket (`InMemoryR2Service(rejectAudioKeys: true)`) that throws on any `audio/` key; `InMemoryAudioStorage` replaces the R2 fake for audio |
| Format | clean | clean | |
| Frontend | unchanged by this branch | | see Deviations 1 |

Exact test counts are from local runs on the branch before the final rebase; CI on the PR re-runs everything on the
merge with `main`.

**Help:** no Help change in any phase (no user-visible surface: storage wiring, a backup pass, operator docs).
**Benchmark:** AWS and Cloudflare both recommend private buckets with presigned access for user uploads; R2
presigned URLs work only on the S3 API endpoint, never on a custom domain, so a bucket with no domain loses nothing.

## Deviations

1. **Baseline (0.3) and frontend checks.** I started D9 while D12's PR 27 was in CI, on a branch from `7f23bdf`, and
   rebased onto `80e7a91` before pushing (nothing was pushed before the rebase). The backend baseline is `main`'s
   green CI plus the counts on `main` (1822 unit, 344 integration; measured on the D10 branch cut from the same `main`). This branch changes no
   frontend file, so `tsc -b`, lint, Vitest and Playwright are the same as on `main`; they ran locally on PR 27's merge
   (identical frontend: Vitest 1432, Playwright 172) and run again in the PR's required "Frontend" check.
2. **`AddAudioStorage` is its own registration in `Program.cs`**, not inside `AddInfrastructure`, because the bucket
   rule needs `IHostEnvironment` and `AddInfrastructure` takes only configuration. Same pattern as `AddAudioProcessing`
   and `AddAiDetection`.
3. **An audio bucket equal to the public bucket counts as no private bucket** (fallback in Dev/Testing, refusal
   elsewhere). The prompt only named "empty"; naming the public bucket would defeat PD4 the same way.
4. **Half an audio token refuses to start everywhere.** The prompt said "audio token when set, else primary"; a
   half-set pair is always a mistake and would otherwise silently fall back to the primary token.
5. **The PB1 Warning is logged when the singleton audio storage is first built** (first upload or job that needs it),
   not at host start. It is once per process either way.
6. **`R2ExportService`'s systemic-failure throw is checked per pass**, after both passes ran, so a broken audio token
   can't hide behind a healthy primary pass, and a broken primary pass doesn't skip the audio pass.
7. **`IR2Service.GetPublicUrl` also warns** for an audio key (the prompt listed calls generally); building a public URL
   for audio is the worst case the guard exists for.

## Open decisions / needs Phi

- **Create the bucket, CORS policy and token** (`docs/infra/private-audio-bucket.md`, steps 1–7), then set
  `R2_AUDIO_BUCKET_NAME` (+ token pair) wherever the API runs outside Development.
- **Check first:** `secrets-rotation-runbook.md` says a `synthcrate-prod-private` bucket exists and the primary token
  can reach it. That text came with the template extraction; if it is real and empty, it can be the audio bucket.

## Known gaps

- **CD (when it is rebuilt):** `docs/infra/cd.yml.inherited` passes `CloudflareR2__*` secrets to the cluster but not
  the three `CloudflareR2__Audio*` ones. CD is disabled and was left untouched (standing rule), but **a deployment
  built from it would refuse to start (PD20)** until those are added.
- Local test uploads made under the PB1 fallback stay in the public dev bucket and become unreadable once the audio
  bucket is set (dev data; the runbook says so).
- The orphan sweep (`OrphanedObjectSweepJob`) still lists only the public bucket. In production the audio bucket has no
  sweep; `IncomingAudioCleanupJob` covers abandoned uploads, and replaced or rejected originals are deleted inline.
  `StoredObjectReferenceReader` item 12 is kept for the Development fallback.
- Streaming URLs for renditions and previews: F12 (audio worker), not here.

## Verify locally

```bash
git checkout main && git pull --ff-only
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~AudioStorage|FullyQualifiedName~PrivateAudioCallers|FullyQualifiedName~PublicBucketAudioGuard|FullyQualifiedName~R2ExportService"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~UploadEndpointTests|FullyQualifiedName~AiDetectionJobTests"
git grep -n "IR2Service" -- SynthCrate.Application/Uploads SynthCrate.Infrastructure/Jobs/HashOriginalJob.cs SynthCrate.Infrastructure/Jobs/AiDetectionJobs.cs   # nothing
# Refusal outside Development (no real credentials; it fails at service registration). Redis needs a value or
# AddInfrastructure fails first. Checked on 2026-11-30 against the Release build:
cd SynthCrate.API/bin/Release/net10.0 && ASPNETCORE_ENVIRONMENT=Production CloudflareR2__AccountId=x   Redis__ConnectionString="127.0.0.1:6380,abortConnect=false" dotnet SynthCrate.API.dll
# → System.InvalidOperationException: CloudflareR2:AudioBucketName must name a private bucket …
```
