# Run report: AI music detection with SH Labs — 2026-11-28

**Prompt:** `docs/claude/overnight-prompt-ai-detection-2026-11-28.md` · **Branch:** `feat/ai-detection` (from `main`
at `aa06be9`, the local merge of `feat/public-catalog-ux`) · **Decisions:** F10 closed, AD1–AD8; D11d superseded for
detection · **Run by:** Claude Code, unattended, as stage 3 of `overnight-runbook-2026-11-28.md`.

## Progress

- [x] P0 Gates
- [x] P1 Domain, persistence, configuration, vendor port
- [ ] P2 Scan requests, dispatcher, rescan sweep
- [ ] P3 Read models and API
- [ ] P4 Creator review request
- [ ] P5 Public and creator UI
- [ ] P6 Admin UI
- [ ] P7 Accessibility and end-to-end pass
- [ ] P8 Close

## §0.1 Git

`git status --short` was empty (the runbook keeps an external tool's `.agents/` folder out of commits through the local
`.git/info/exclude`), so no checkpoint commit was needed. `feat/public-catalog-ux` exists and **is** merged into `main`
(locally, by the runbook), so this branch starts from a `main` that contains it.

## §0.2 Baseline

`main` at `aa06be9` has exactly the tree of `feat/public-catalog-ux` at `c65bc6e` (`git diff --stat` empty), on which
the runbook's stage 2 gate had just run every suite. Those counts are this run's baseline:

| Suite | Result |
|---|---|
| Release build | 0 errors, 0 warnings |
| Unit | 1,805 passed |
| Integration (Docker MySQL) | 323 passed |
| Frontend `tsc -b` | clean |
| Frontend lint | 0 errors, 7 warnings |
| Vitest | 1,441 passed in 137 files |
| Playwright (both colour-scheme projects) | 162 passed |

Local note: port 5173 belongs to another app on this machine, so e2e runs use SynthCrate's Vite on 5199 with
`PLAYWRIGHT_BASE_URL=http://localhost:5199`.

## P0: Gates — done

1. **SH Labs docs, terms and privacy re-read 2026-11-28** (`https://shlabs.music/docs`, `/terms`, `/privacy`).
   - Endpoint, auth and input match §1: `POST https://shlabs.music/api/v1/detect`, header `X-API-Key`, JSON with one
     of `audioUrl`, `spotifyTrackId`, `isrc`; optional `include_chunks`, `include_waveform`. **`audioUrl` is accepted**,
     so P1–P3 go ahead. No file upload.
   - Response names match §1: `result.{duration, probability_ai_generated, prediction, confidence_score,
     spectral_probabilities, temporal_probabilities, most_likely_ai_type, treblo_probability, stem_verdict,
     spectral_chunks, waveform, analyzed_duration}`, top level `version`, `response_time`, `audio_source`, `notice`,
     `usage`, and `cached` on some errors.
   - **Differences from §1, used in the adapter:** `usage` is `{ daily_remaining, monthly_remaining }`;
     `stem_verdict` is `{ vocal, instrumental }`; `spectral_chunks` rows are `{ start, ai, pure }` (processed share is
     `ai - pure`; a trailing window under 10 s is not scored); `analyzed_duration` is present only when a track over
     300 s was cut (with chunks or waveform requested). A backup model may answer without `spectral_chunks`; the scan
     then has no windows and the page says "Inconclusive" (AD5 needs windows).
   - **`Retry-After` is not documented** for 429 ("retryable after the window it names"). The adapter honours the
     header when sent and otherwise backs off (P2).
   - Errors as in §1: 400 (unusable audio, do not retry; e.g. "Audio file is shorter than 10s."), 401, 429, 500/503.
   - **Data terms (for Legal, O2/AD7):** the Privacy Policy (updated 23 Nov 2026) now says audio is analysed and then
     discarded, not kept, not listened to by a person, and not used to train any model; results (scores only) may be
     cached for up to 24 hours under a one-way hash of the audio location; request logs are deleted after about a
     month. The Terms (30 Jun 2026) describe results as probabilistic and bar using one as the sole basis for an
     accusation, takedown or other adverse decision. This **narrows** O2 but does not close it: Legal still reviews
     (AD7 keeps `VendorTermsReviewed=false`). The "sole basis" clause matches AD6 (flags only, nothing automatic) and
     is worth Legal's attention for the public score (AD2).
2. Live code quoted in §1 matches `main`: `HashOriginalJob` success path, `ModerationFlagType`,
   `AudioProcessingRegistration.UsesDevGateway`, the `IR2Service`/`NullR2Service` switch, `start.sh`'s export block,
   the three "does not run AI detection" sentences (`ProvenanceBadge.tsx:36`, `helpContent.ts:427`,
   `user-manual/index.html:537`; line numbers moved), `FlagsTab`, the recurring-job block and the options binding.
3. `git grep -n -i "AiDetection\|ShLabs"` outside `docs/` returned nothing; `Track` had no detection fields.

**Help:** no Help change (no user surface).

## P1: Domain, persistence, configuration, vendor port — done

- `Domain/AiDetection/TrackAiScan.cs`: append-only scan entity with the §1.1 columns, `Start`, `Complete` (computes
  AD5 in the entity), `FailRetryable`, `FailPermanent`, `Skip`, plus `RecoverStuck` (used by the dispatcher's
  stuck-row recovery). `Domain/AiDetection/AiDetectionResult.cs`: `AiScanTrigger`, `AiScanStatus`,
  `AiScanPrediction`, `AiDetectionWindow`, `AiDetectionResult`, `AiDetectionOutcome` (`Success`, `PermanentFailure`,
  `RetryableFailure`), `AiScanFailureCodes`.
- `Track.AiScoreHiddenReason` with `HideAiScore(reason, now)` (reason required) and `ShowAiScore(now)`.
- `ModerationFlagType`: `AiScanScoresHuman`, `AiVocalsDeclarationMismatch`, `AiScanReviewRequested` (fit the
  existing `varchar(40)`).
- Migration `20261128171547_AddAiDetection`. `Up`: adds `tracks.AiScoreHiddenReason varchar(300) NULL`; creates
  `track_ai_scans` (all §1.1 columns; enums as strings; decimals `(8,2)` / `(5,2)`; FK to `tracks` with cascade
  delete); indexes `ix_track_ai_scans_track_status_completed_at (TrackId, Status, CompletedAt)` and
  `ix_track_ai_scans_status_priority_requested_at (Status, Priority, RequestedAt)`. Backward compatible.
  **Deviation:** `VendorResponseJson` is `mediumtext`, not `text`: MySQL `text` holds 65,535 bytes, one short of the
  64 KiB cap even in ASCII.
- `Application/AiDetection/AiDetectionOptions.cs` (`AiDetection` section, defaults as §1.5), bound beside
  `UploadOptions` with validation (`RescanIntervalDays` 1–365, `ChunkAiThreshold` 0–100, `MaxAttempts` ≥ 1).
  `appsettings.json` carries the non-secret defaults and `"ApiKey": ""`.
- `Domain/Interfaces/IAiMusicDetector.cs` (the port). `Infrastructure/Services/AiDetection/`:
  `ShLabsAiMusicDetector` (typed client `"ShLabs"`, `X-API-Key` per request, status mapping as §1.8, one Warning per
  process on 401, **all HTTP client logging removed** with `RemoveAllLoggers()` so neither the presigned URL in the body
  nor the key header can reach a log), `NotConfiguredAiMusicDetector`, `FakeAiMusicDetector` (Testing only, never
  Development; deterministic per track id parsed from the presigned URL; tests can swap its behaviour),
  `RedisAiDetectionQuota`, and `AddAiDetection` (Testing → fake; key set → SH Labs; else not configured), called from
  `Program.cs` beside `AddAudioProcessing`.
- `IAiDetectionQuota` (`Application/AiDetection/AiScanRequests.cs`) with the Redis implementation: keys
  `aidetect:min:{yyyyMMddHHmm}`, `aidetect:day:{yyyyMMdd}`, `aidetect:month:{yyyyMM}` (INCR + EXPIRE, a refused
  reservation rolled back), `aidetect:pause-until`, `aidetect:vendor-usage`.
- Local wiring (§1.6): `.env.example` gains an empty `SHLABS_API_KEY=` with its comment; the run skill's `start.sh`
  exports `CloudflareR2__*` from `R2_*` and `AiDetection__ShLabs__ApiKey` from `SHLABS_API_KEY` (never echoed);
  `SKILL.md` gotcha added. `docker-compose.yml` untouched: **the containerised API needs
  `AiDetection__ShLabs__ApiKey` too when infra work resumes.**
- Tests: unit `TrackAiScanTests` (AD5 boundary, rounding, no windows, state machine, illegal transitions,
  max-attempts failure, stuck recovery, priorities, 64 KiB cap), `ShLabsAiMusicDetectorTests` (200 field mapping and
  request shape, the four predictions, 400 both codes, 401, 429 with and without `Retry-After`, 500/503, timeout, no
  key, no log line ever contains the URL, key or body, undocumented 200 body), `RedisAiDetectionQuotaTests` (minute,
  day and month limits, rollback, pause, vendor usage). Integration `AiDetectionWiringTests` (migration applied,
  options bind, Testing → fake, Development without key → not configured, key → SH Labs).
- **Deviation:** the prompt asks for the quota store to be tested "against the integration Redis". Neither the
  integration suite nor CI has a Redis server (CI starts only MySQL; the suite fakes Redis elsewhere too), so the store
  runs against a dictionary-backed `IDatabase` that implements the commands it uses.
- The fixture in `ShLabsAiMusicDetectorTests` is marked "hand-built from docs 2026-11-28; replace with a real captured
  response, with any personal data removed".

**Help:** no Help change (no user surface yet).
