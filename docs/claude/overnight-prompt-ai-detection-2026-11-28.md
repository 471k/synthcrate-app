# Overnight master prompt: AI music detection with SH Labs (2026-11-28)

**Requester:** Phi · **Origin:** Engineering Consultation chat 2026-11-28 ("Feature for music detection"; project doc
"AI Music Detection Sources": shlabs.music, submithub.com, soundpatrol.com). Closes open decision **F10**
(`docs/specs/ai-detection-vendor.md`) and supersedes **D11d** for detection only. · **Mode:** fully autonomous, no
user present. Take the most reasonable reading, record it in the run report, never stop to ask, except where a rule
below says STOP.
**Assumed tenancy model:** global catalog + ownership guards (Decisions Log, 2026-11-24). **Assumed soft delete:**
non-tenant `DeletedAt` filter (2026-11-27). **Assumed visibility rule:** `CatalogVisibility` + D11b (taken down 410,
other hidden 404). Do not change any of them.
**Verified against live source** (`main`, HEAD `9e93329`, 2026-11-28). Line numbers are from that checkout; re-find
them by content if they have moved.
**Sequencing:** run **after** `overnight-prompt-public-catalog-ux-2026-11-28.md`. That run rewrites the shell of
`PublicTrackPage.tsx`. This run touches that file in **one place only** (§P5.1), so it merges either way.

**Purpose.** Every uploaded track gets scanned by SH Labs' AI-music detector. The result is stored with its full
history and shown **publicly** on the track page as an **AI involvement percentage**, with the detector's verdict,
likeliest generator and vocals/instrumental split. Creators see the same on their track page and can ask for a review.
Admins get a detection page with quota, backlog and per-track controls. Mismatches with the creator's declaration
raise moderation flags; flags never act on their own. New uploads are always scanned; the whole catalog is rescanned
every `AiDetection:RescanIntervalDays` (default 30).

---

## 0. Before anything

### 0.1 Git: checkpoint, then branch or resume
Run exactly this, inside `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`:

```bash
git status --short
# if non-empty: commit a checkpoint (never stash). Expected: docs/claude/* from consultation chats, AGENTS.md.
git add -A && git commit -m "chore: checkpoint before AI detection"
git checkout main
git branch --list feat/ai-detection | grep -q . && git checkout feat/ai-detection || git checkout -b feat/ai-detection
```
- If the branch already exists, resume: read the run report's progress section and continue from the first unchecked
  phase. Never recreate it.
- If `git status` after the checkpoint shows anything outside `docs/` and `AGENTS.md`, list it in the run report and
  STOP: someone has uncommitted code work.
- If `feat/public-catalog-ux` exists and is **not** merged into `main`, carry on from `main` anyway and note it in
  the run report. Do not merge or rebase it.
- Do not push. Do not open a PR.

### 0.2 Baseline (record in the run report before changing anything)
`dotnet build SynthCrate.slnx -c Release` (warnings by code), unit and integration tests (Docker running),
`cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test`, and Playwright
(`corepack pnpm exec playwright test`). If anything is red before you start, record it and STOP. Use your own
counts as the baseline; the last recorded counts are in the most recent `docs/claude/run-report-*.md`.

### 0.3 Run report
Create `docs/claude/run-report-ai-detection-2026-11-28.md` with a progress checklist (P0–P8), the baseline, and a
section per phase. Update it at the end of every phase.

---

## 1. Facts this prompt relies on (verified 2026-11-28; re-check the vendor docs once in P0)

**SH Labs API** (`https://shlabs.music/docs`, read 2026-11-28):
- `POST https://shlabs.music/api/v1/detect`, results returned synchronously, usually in 5–10 s. Auth header
  `X-API-Key`.
- Input: JSON with **one** of `audioUrl` (MP3, WAV, M4A, MP4, FLAC), `spotifyTrackId`, `isrc`. **No file upload.**
  SynthCrate sends `audioUrl` = a short-lived presigned R2 GET URL of the original. Optional booleans
  `include_chunks`, `include_waveform`. This run sends `include_chunks: true`, `include_waveform: false`.
- Limits: files under 100 MB; audio shorter than 10 s is rejected; **only the first 300 s are analysed**, and the
  cut point is reported as `analyzed_duration`.
- Response (`result.*`): `duration`; `probability_ai_generated` (0–100); `confidence_score` (0–100); `prediction`
  ∈ {"Human Made", "Pure AI Generated", "Processed AI Generated"}; `spectral_probabilities` and
  `temporal_probabilities` (human / processed_ai / pure_ai %); `most_likely_ai_type` (Suno, Udio, Mureka, Treblo,
  ElevenLabs Music, Google Lyria 3, MiniMax Music, Flow, Sonauto, Riffusion, "Other AI"; absent for human-made);
  `treblo_probability` (only when above 85); `stem_verdict` (vocal and instrumental AI probability, each nullable,
  present only when stems were split); `spectral_chunks` (with `include_chunks`: one row per 10 s window, `start`,
  `ai` 0–100, `pure` 0–100; spectral model only, so these do not average to `probability_ai_generated`). Top level:
  `version`, `response_time` (ms), `audio_source` ("full" | "preview"), optional `notice`, `usage` (remaining daily
  and monthly requests).
- Errors: `400` unusable audio, do not retry; `401` bad key; `429` rate limited, retry only after the stated window;
  `500`/`503` retry with backoff. File-caused failures are cached for an hour (`"cached": true`).
- Plan limits: Verified (free) 10,000/month, 500/day, 10/min · Pro 100,000/month, 5,000/day, 15/min ·
  Business 250,000/month, 10,000/day, 30/min.
- Vendor caveats: pure AI is claimed at 99.4%+ accuracy, lower after third-party mastering; positive results "should
  be examined closely before making any accusations"; model last updated September 2026.
- **Not stated anywhere public:** data retention, deletion, or training on submitted audio. See AD7.

**Exact JSON casing is not fully shown in the public docs.** Build the response DTO from the field names above with
`[JsonPropertyName]` on every property, and accept unknown fields. If P0's re-read shows different names, use the
docs and record the difference.

**SubmitHub** has no detection API. Its "AI Song Checker" is SH Labs' consumer front end. Nothing to integrate.
**SoundPatrol** offers "Provenance" (detection across 16+ generators with model attribution) and a neural-fingerprint
enforcement engine. No public API or pricing; sales-led. Spec only in this run (§6).

**Live code this run builds on** (quoted from `main` at `9e93329`):

`SynthCrate.Infrastructure/Jobs/HashOriginalJob.cs`, end of `ProcessAsync` (the success path):
```csharp
        await db.SaveChangesAsync(ct);
        await processing.SubmitAsync(track.Id, ct);
        return result;
```
The two earlier returns (`"rejected (identical to the creator's own track)"`, the skip paths) must **not** request a
scan.

`SynthCrate.Domain/Moderation/ModerationFlagType.cs`:
```csharp
public enum ModerationFlagType
{
    DuplicateAudio,
    ProtectedNameMatch,
    RepeatOffenderThreshold,
    ReporterAbuse,
}
```

`SynthCrate.Infrastructure/Services/AudioProcessingGateways.cs` holds the allow-list pattern to copy for the test
double: `AudioProcessingRegistration.UsesDevGateway(IHostEnvironment)` returns true for Development and
`"Testing"` only.

`SynthCrate.Infrastructure/Extensions/InfrastructureServiceExtensions.cs` lines ~147–167: `IR2Service` is
`R2Service` when `CloudflareR2:AccountId` is set, otherwise `NullR2Service`, whose
`GeneratePresignedReadUrlAsync` **throws** `InvalidOperationException("Cloudflare R2 is not configured.")`.

`.claude/skills/run-synthcrate-app/start.sh` lines 49–53 export only the environment, connection strings, Redis,
JWT and Hangfire dashboard variables. It does **not** export `CloudflareR2__*`, so under the run skill the app
uses `NullR2Service` and uploads fail at presign. Docker Compose (`docker-compose.yml` lines 171–175) maps them for
the containerised API.

`frontend/src/features/tracks/components/ProvenanceBadge.tsx` line 36, `helpContent.ts` line 412 and
`public/user-manual/index.html` line 521 all say **"SynthCrate does not run AI detection."** After this run that is
false. All three must change in this run.

`frontend/src/features/moderation/components/ModerationQueuePage.tsx` `FlagsTab` (~line 354) renders `{f.type}`
raw.

Recurring jobs are registered in `SynthCrate.API/Program.cs` inside `if (isOneTimeSetupRun)` (lines ~139–195),
following the `recurringJobs.AddOrUpdate<…>("kebab-id", j => j.RunAsync(CancellationToken.None), cron)` shape.
Options are bound with `services.Configure<T>(configuration.GetSection(T.SectionName))` in
`InfrastructureServiceExtensions.cs` (see `UploadOptions`, line ~212). Admin commands are audited by implementing
`IAuditableCommand` (`AuditLogBehavior`); see `PublishTrackCommand` in
`Application/Tracks/Commands/ProvenanceCommands.cs`. Creator reads of an owned track go through
`CatalogOwnershipGuard.LoadOwnedTrackAsync(db, trackId, user, ct)` (404 for others, admin passes).

---

## 2. Decisions already made / open decisions

### 2.1 Already made (follow exactly; do not re-decide)

| ID | Decision | Source |
|---|---|---|
| AD1 | **Vendor: SH Labs now, SoundPatrol later.** Build a vendor-neutral port (`IAiMusicDetector`) with one real adapter (SH Labs). SoundPatrol is a spec only (§6). | Phi, chat 2026-11-28 |
| AD2 | **Public score.** The result is visible to everyone: guests, listeners, creators, admins. | Phi, chat 2026-11-28 |
| AD3 | **On by default** in every environment (`AiDetection:Enabled = true`). The app is local only today. | Phi, chat 2026-11-28 |
| AD4 | **Scan every new upload**, and **rescan the catalog** every `AiDetection:RescanIntervalDays` (default **30**; Phi said "15 or 30", so the setting accepts 15). The first rescan sweep after deploy is the backfill of existing tracks. | Phi, chat 2026-11-28 |
| AD5 | **The headline number is "AI involvement %"** = the share of analysed 10-second windows whose `spectral_chunks[].ai` ≥ `AiDetection:ChunkAiThreshold` (default 50), rounded to a whole percent. It is **not** `probability_ai_generated`: that is the detector's certainty that the track is AI, not how much of it is AI. Store both, plus the mean of the window scores. | Consultation recommendation, accepted by Phi ("do whatever you recommend") |
| AD6 | **Detection never gates, removes, demotes or ranks anything.** No effect on publishing, charts, search, SEO or visibility. Mismatches raise moderation flags only. | F10 spec; CLAUDE.md "a flag never acts on its own" |
| AD7 | **Legal review of SH Labs' data terms is a production launch blocker, not a switch.** Record it in the Decisions Log and surface it on the admin page (§P6) via `AiDetection:VendorTermsReviewed` (default `false`). Never block anything on it. | Phi, chat 2026-11-28 ("keep in mind when is launched") |
| AD8 | **The decision note lives at the top of this prompt.** No separate ADR file. Record AD1–AD7 as Decisions Log rows in P8. | Phi ("do whatever you recommend") |
| — | Tenancy: global catalog + ownership guards | Decisions Log 2026-11-24 |
| — | D11b: taken down 410, other hidden 404 | Decisions Log 2026-11-28 |

**Benchmark position (record it in the Decisions Log with AD2).** No peer shows a public numeric AI score.
Traxsource (SH Labs + SoundPatrol, since 1 July 2026) shows labels: Human-Made, AI-Assisted, and "inconclusive" or
"not scanned", and removes fully AI tracks. It has a rebuttal process and says detection is imperfect. Deezer tags
fully AI tracks and drops them from recommendations. Bandcamp bans music made wholly or substantially by AI. A
public percentage is a **deliberate divergence**. It is mitigated by the rules in §P5: a confidence floor below
which the page says "Inconclusive", the scan date and model version, a "can be wrong" line linking to Help, a
creator review request, and an admin "hide score" override.

### 2.2 Open: decide as written, flag in the run report, never guess further

| # | Question | Owner | What this run does |
|---|---|---|---|
| O1 | SH Labs plan (Verified / Pro / Business) | Finance | Limits are configuration, defaulting to Verified: 10/min, 500/day, 10,000/month. The admin page shows whether the backlog fits the interval. |
| O2 | SH Labs data retention, deletion and training terms; uploader-terms disclosure | **Legal** | AD7: launch blocker, shown on the admin page. Nothing blocked. |
| O3 | Public score on catalog cards (charts, genre, release lists) and in JSON-LD or meta descriptions | Phi | **Track page only.** Not in `SeoPayloadBuilder`, JSON-LD, meta description or crawler shell (schema.org has no property for it, and a search snippet keeps a corrected number for weeks). Report it as a follow-up. |
| O4 | Thresholds: `ChunkAiThreshold` 50, `MinConfidenceToShowPublicly` 60, `HumanScoreFlagConfidence` 80, `VocalsMismatchThreshold` 85 | Phi / Product | Engineering placeholders in configuration. Listed in the run report. |
| O5 | Tracks longer than 300 s are analysed on the first 5:00 only | Product | The page says "Based on the first 5:00" when `analyzed_duration` < `duration`. No stitching of several calls. |
| O6 | Which tracks the rescan covers | Phi | `Published` and `Processed` tracks with an original. Not `Failed`, `TakenDown`, `Hidden`, soft-deleted, or tracks with no original. |
| O7 | Mapping SH Labs generator names onto `AiGenerator` rows to flag a generator mismatch | Phi | **Not built.** The admin and creator views show the declared generator and the detected one side by side. No flag. |
| O8 | Final public wording | Marketing | Use the strings in §P5 exactly. |

---

## 3. Do not touch (with reasons)

| Path / area | Reason |
|---|---|
| Pena e Artë repo or checkout | Separate project. |
| Dormant modules (Billing, Subscriptions, PromoCodes, Referrals, payment plumbing) | Dormant by decision. |
| Merged migrations | Never edit one. Add a new migration. |
| Auth, Identity, JWT, OAuth | Security-sensitive; not in scope. |
| `Track.Publish`, `CatalogVisibility`, chart code (`Application/Charts`, `Application/Plays`), `SeoPayloadBuilder`, `JsonLd` | AD6 and O3: detection must not change publishing, visibility, charts or SEO. |
| `TrackProvenance.AiClassification` | Stays null (F15 is still open). Detection does not compute it. |
| `PublicTrackPage.tsx` beyond the single insertion in §P5.1; `PublicCatalogPages.tsx`, `ChartPage.tsx`, catalog cards | The public-catalog-ux run owns them. |
| `k8s/`, `docker/`, CI workflows, `docker-compose.yml` | Infra changes are not in scope. Local wiring goes through the run skill only (§P1.6). |
| `.csproj`, `package.json`, lockfiles | No package changes (§4). |
| `.env`, Vault, any secret value | Never read, print or write a secret value. Add **empty** placeholders to `.env.example` only. |

---

## 4. Constraints (restated every time)

### 4.1 Backend
- **No new NuGet or npm packages.** `System.Net.Http.Json` and `System.Text.Json` are in the framework. No Polly:
  retries are the dispatcher's attempt count. If a task seems to need a package, stop that task, write
  "package flag: name, why" in the run report, and continue with other work.
- Explicit C# types (`var` only when the type is obvious from the right-hand side). Records for commands, queries and
  DTOs.
- **MediatR + FluentValidation; no logic in endpoints.** Every new command and query has a validator, even an empty
  one (`GetAdminAiGeneratorsValidator` shows the shape).
- **Every endpoint `.RequireAuthorization("<Policy>")`.** The only anonymous route touched is the existing
  `GET /api/v1/tracks/{slug}`, which gains fields and keeps its `public-read` rate limit. No new AllowAnonymous row.
- **Ownership:** creator reads and writes on a track go through `CatalogOwnershipGuard.LoadOwnedTrackAsync`, plus
  `EnsureNotSuspended` for writes. Each gets an integration test proving another creator gets 404.
- **State in Redis or the database, never in memory:** quota counters, the 429 pause and dispatcher state (CLAUDE.md
  "Never").
- **Never log PII or secrets.** Log `track_id`, scan id, outcome and status codes only. **Never log the presigned URL**
  (it is a bearer credential to unreleased audio), the API key, or the request body. Do not add HTTP request or body
  logging to the `ShLabs` client.
- **Serilog message templates only.** Each job writes exactly **one** Information line per run
  (`architecture.md` "Jobs: one line per run").
- **No secret in source.** The key comes only from `AiDetection__ShLabs__ApiKey` (environment) or Vault. Never in
  `appsettings.json`, tests, fixtures or docs.
- **Tests ship with every change.**

### 4.2 Frontend
- TypeScript strict, **no `any`**. RTK Query for all data. **No `useEffect` for data fetching** (approved
  exceptions: none in this run). Named exports, no barrel re-exports. `usePermission` for role checks, never inline
  role logic. 44 px touch targets below `sm`. `DataTable` with `mobileCard` for lists of more than 3 columns.
- Every new view has **loading, error (with "Try again") and empty states**, works at 360 px, and uses
  `LiveAnnouncement` for async results. Destructive or public-facing admin actions use an `AlertDialog`
  confirmation.

---

## P0. Gates (no code)

1. Re-read `https://shlabs.music/docs` and the SH Labs Terms and Privacy pages. Record in the run report: the exact
   request and response field names, and anything about retention or training (quote at most one short phrase; else
   paraphrase). If the endpoint, auth header or input contract differs from §1, adapt the adapter and record it. If
   the API no longer accepts `audioUrl`, STOP P1–P3 and continue with P4–P8 against the fake detector.
2. Confirm the live code quoted in §1 still matches. Re-find anything that moved.
3. Confirm `Track` has no detection fields and that no `AiDetection` options section exists (`git grep -n -i
   "AiDetection\|ShLabs"` returns nothing outside `docs/`).

**Help:** no Help change (no user surface). **Benchmark:** none (gate).

---

## P1. Domain, persistence, configuration, vendor port

### 1.1 Entity `TrackAiScan` (`SynthCrate.Domain/AiDetection/TrackAiScan.cs`)
Append-only history: one row per scan request. Private setters; state changes only through methods; invalid
transitions throw `BusinessRuleViolationException`.

| Property | Type | Notes |
|---|---|---|
| `Id` | `Guid` | |
| `TrackId` | `Guid` | FK to `Track`, cascade on hard delete |
| `Trigger` | `AiScanTrigger` | `Upload`, `Rescan`, `AdminRequest`, `CreatorReviewRequest` |
| `Status` | `AiScanStatus` | `Pending` → `Running` → `Completed` \| `Failed` \| `Skipped`; `Running` → `Pending` (retryable failure, attempts < max) |
| `Priority` | `int` | Upload 0, AdminRequest 0, CreatorReviewRequest 1, Rescan 2 (lower runs first) |
| `Attempts` | `int` | incremented on `Start` |
| `RequestedAt`, `StartedAt?`, `CompletedAt?`, `NextAttemptAt?` | `DateTime` | UTC |
| `Vendor` | `string(32)` | `"ShLabs"` |
| `VendorModelVersion` | `string(64)?` | response `version` |
| `AudioSource` | `string(16)?` | `"full"` \| `"preview"` |
| `DurationSeconds`, `AnalyzedDurationSeconds` | `decimal(8,2)?` | |
| `ProbabilityAi`, `Confidence` | `decimal(5,2)?` | 0–100 |
| `Prediction` | `AiScanPrediction?` | `HumanMade`, `PureAi`, `ProcessedAi` |
| `MostLikelyGenerator` | `string(64)?` | vendor wording, e.g. "Suno" |
| `VocalsAiProbability`, `InstrumentalAiProbability` | `decimal(5,2)?` | from `stem_verdict`, null when absent |
| `WindowCount`, `AiWindowCount` | `int?` | from `spectral_chunks` |
| `AiInvolvementPercent` | `int?` | AD5; null when `WindowCount` is 0 or null |
| `MeanWindowAiScore` | `decimal(5,2)?` | |
| `ChunkThresholdUsed` | `int?` | the threshold at compute time, so history stays explainable |
| `FailureCode` | `string(48)?` | system codes only: `too_short`, `unusable_audio`, `unauthorized`, `rate_limited`, `vendor_error`, `timeout`, `original_missing`, `not_configured` |
| `VendorResponseJson` | `text?` | the response with `waveform` removed, capped at 64 KiB (truncate and set a `…truncated` marker). It holds no personal data, so it can be kept for disputes. |

Methods: `Start(now)`, `Complete(AiDetectionResult result, int chunkThreshold, now)` (computes AD5 in the entity,
unit-tested), `FailRetryable(code, nextAttemptAt, maxAttempts, now)` (back to `Pending`, or `Failed` once attempts
are used up), `FailPermanent(code, now)`, `Skip(code, now)`.

### 1.2 Track override (`Track.cs`)
Add `public string? AiScoreHiddenReason { get; private set; }` with `HideAiScore(string reason, DateTime now)` and
`ShowAiScore(DateTime now)`. It survives rescans. It hides the **public** score only; the creator and admins still see
the result, with a note that it is hidden.

### 1.3 Flag types (`ModerationFlagType.cs`)
Append: `AiScanScoresHuman`, `AiVocalsDeclarationMismatch`, `AiScanReviewRequested`.
`ModerationFlagConfiguration.cs` line 14 stores `Type` as a string with `HasMaxLength(40)`; the longest new name is
27 characters, so no column change.

### 1.4 Migration
`dotnet ef migrations add AddAiDetection --project SynthCrate.Infrastructure --startup-project SynthCrate.API`.
Table `track_ai_scans` (`TableNaming.ApplySnakeCase` in `AppDbContext.OnModelCreating` converts names; still add a
`TrackAiScanConfiguration` under `Persistence/Configurations/` with enums `HasConversion<string>()` like
`ModerationFlagConfiguration`), indexes `(TrackId, Status, CompletedAt)` and `(Status, Priority, RequestedAt)`;
column `AiScoreHiddenReason varchar(300) NULL` on `tracks`. Backward-compatible (all
nullable or new). Review the generated SQL; paste the `Up` summary into the run report. MySQL has no partial unique
index, so "one open scan per track" is enforced in code (§2.1) and tested.

### 1.5 Options `AiDetectionOptions` (`SynthCrate.Application/AiDetection/AiDetectionOptions.cs`, `SectionName = "AiDetection"`)
```
Enabled = true                     // AD3
VendorTermsReviewed = false        // AD7, shown on the admin page; blocks nothing
RescanIntervalDays = 30            // AD4; validated 1..365
ChunkAiThreshold = 50              // O4
MinConfidenceToShowPublicly = 60   // O4
HumanScoreFlagConfidence = 80      // O4
VocalsMismatchThreshold = 85       // O4
MaxAttempts = 3
PresignedUrlTtlMinutes = 15
Limits: PerMinute = 10, PerDay = 500, PerMonth = 10000   // O1, Verified plan
ShLabs: BaseUrl = "https://shlabs.music", TimeoutSeconds = 60, ApiKey = ""   // key from env/Vault only
```
Add the non-secret defaults to `appsettings.json` under `"AiDetection"` with `"ApiKey": ""`, the same as the
existing empty keys. Bind with `services.Configure<AiDetectionOptions>(…)` next to `UploadOptions`.

### 1.6 Local wiring (the only non-application files this run edits)
- `.env.example`: add empty `SHLABS_API_KEY=` with a comment ("SH Labs AI detection; get a key at shlabs.music;
  never commit a value").
- `.claude/skills/run-synthcrate-app/start.sh`: in the export block (lines 49–53), export
  `CloudflareR2__AccountId/AccessKeyId/SecretAccessKey/BucketName/PublicUrl` from the `R2_*` variables, and
  `AiDetection__ShLabs__ApiKey="${SHLABS_API_KEY:-}"`. Never echo them. Update `SKILL.md`'s gotchas: "Uploads and AI
  detection need a dev R2 bucket and an SH Labs key in `.env`; without them uploads fail at presign and scans stay
  pending (not configured)."
- Do **not** edit `docker-compose.yml` (§3). Note in the run report that the containerised API needs the same
  variable when infra work resumes.

### 1.7 Port (`SynthCrate.Domain/Interfaces/IAiMusicDetector.cs`)
```csharp
public interface IAiMusicDetector
{
    string Vendor { get; }
    bool IsConfigured { get; }
    Task<AiDetectionOutcome> DetectAsync(Uri audioUrl, CancellationToken ct);
}
```
`AiDetectionOutcome` is a discriminated record: `Success(AiDetectionResult)`, `PermanentFailure(code)`,
`RetryableFailure(code, TimeSpan? retryAfter)`. `AiDetectionResult` is vendor-neutral: every field in §1.1 except
the ids, plus a list of `(decimal StartSeconds, decimal Ai, decimal Pure)` windows and the raw JSON.

### 1.8 Adapters (`SynthCrate.Infrastructure/Services/AiDetection/`)
- `ShLabsAiMusicDetector`: typed `HttpClient` named `"ShLabs"` (`services.AddHttpClient<…>` with
  `BaseAddress = BaseUrl`, `Timeout = TimeoutSeconds`). Sets `X-API-Key` per request from options; never on a log
  scope. Body `{ "audioUrl": "...", "include_chunks": true, "include_waveform": false }`. Maps: 200 → Success;
  400 → Permanent (`too_short` when the message says shorter than 10 s, else `unusable_audio`); 401 → Permanent
  `unauthorized` (also log one Warning per process: "SH Labs rejected the API key", no key); 429 → Retryable
  `rate_limited` with `Retry-After` when present; 5xx, timeout, `HttpRequestException` → Retryable. `IsConfigured` =
  key non-empty.
- `NotConfiguredAiMusicDetector`: `IsConfigured = false`; never called by the dispatcher.
- `FakeAiMusicDetector` (Testing environment **only**, allow-list copied from
  `AudioProcessingRegistration.UsesDevGateway` but **excluding Development**, so local dev with a key hits the real
  API): deterministic results keyed by track id for tests.
- Registration `AddAiDetection(this IServiceCollection, IConfiguration, IHostEnvironment)`: Testing → fake;
  otherwise SH Labs when the key is set, else not-configured.

### 1.9 Quota store (`IAiDetectionQuota`, Redis implementation)
Keys `aidetect:min:{yyyyMMddHHmm}`, `aidetect:day:{yyyyMMdd}`, `aidetect:month:{yyyyMM}` (UTC), `INCR` with
`EXPIRE`, and `aidetect:pause-until` (set on 429). `TryReserve()` returns false when any limit is reached or a pause
is active. `RecordVendorUsage(remainingDaily, remainingMonthly)` stores the last `usage` block for the admin page.
Counters are the source of truth for throttling; vendor `usage` is shown beside them.

**Tests (P1).** Unit: AD5 computation (0 windows → null; threshold boundary 50 counts; rounding);
state-machine transitions and illegal ones; `FailRetryable` turning into `Failed` at `MaxAttempts`;
`VendorResponseJson` truncation; adapter mapping for 200/400 (both codes)/401/429 with and without `Retry-After`/500/
timeout, using a stub `HttpMessageHandler` and a fixture **hand-built from the documented field names** (mark it
"hand-built from docs 2026-11-28; replace with a real captured response, with any personal data removed"); the
adapter never puts the URL or key into a log (assert on a captured logger); quota store against the integration
Redis (minute, day and month limits; pause). Integration: migration applies; options bind; Testing resolves the
fake.

**Help:** no Help change (no user surface yet). **Benchmark:** Traxsource runs two vendors (SH Labs and
SoundPatrol); the vendor-neutral port keeps that option open (AD1).

Commit: `feat(ai-detection): scan history, vendor port, SH Labs adapter and quota store`.

---

## P2. Scan requests, dispatcher, rescan sweep

### 2.1 Requesting a scan (`Application/AiDetection/AiScanRequests.cs`)
`AiScanRequester.RequestAsync(trackId, trigger, now)`: if the track has an open (`Pending`/`Running`) scan, do
nothing and return it (one open scan per track). Otherwise add a `Pending` row. Used by:
- `HashOriginalJob` success path: add `IAiScanRequester` to the constructor and request (`Upload`) **before**
  `processing.SubmitAsync`, inside the same `SaveChangesAsync`. Not on rejection or skip paths. When
  `AiDetection:Enabled` is false, request nothing. Update its XML summary and the outcome string
  (`"hashed, AI scan requested"`).
- the rescan sweep, the admin "Rescan now" command and the creator review request (P4, P6).

### 2.2 `AiDetectionDispatchJob` (Infrastructure/Jobs, recurring every minute, `[DisableConcurrentExecution(120)]`)
1. If `!Enabled` → one line "disabled", return. If `!detector.IsConfigured` or `IR2Service` is `NullR2Service` →
   one line "not configured, {Pending} pending", return. Scans stay `Pending`.
2. Take up to `Limits.PerMinute` `Pending` scans with `NextAttemptAt` null or due, ordered by `Priority`, then
   `RequestedAt`. For each, stop when `TryReserve()` is false.
3. For each: load the track (ignore soft-deleted). No original → `Skip("original_missing")`. `Start`, save;
   presign `GeneratePresignedReadUrlAsync(OriginalObjectKey, TimeSpan.FromMinutes(PresignedUrlTtlMinutes))`; call
   the detector; apply the outcome (`Complete`, `FailPermanent`, `FailRetryable` with `NextAttemptAt` = now +
   `retryAfter` or 2^attempts minutes; a 429 also sets the Redis pause); save after **each** scan, so a crash loses at
   most one.
4. After `Complete`, run the flag rules (§2.4) in the same save.
5. One line: `"AiDetectionDispatchJob checked {N} scan(s): {Completed} completed, {Retry} to retry, {Failed} failed, {Skipped} skipped, {Throttled} throttled"`.
6. Recover stuck rows: a `Running` scan older than 10 minutes is returned to `Pending` (counts as an attempt).

### 2.3 `AiDetectionRescanSweepJob` (daily 03:45 UTC)
Request `Rescan` for every track in scope (O6) whose latest `Completed` scan is older than `RescanIntervalDays`, or
which has none, and has no open scan. Requests are cheap rows; the dispatcher drains them under quota. Batch by
500. One line: `"AiDetectionRescanSweepJob checked {N} track(s): {M} queued, {Open} already queued"`.
Register both jobs in `Program.cs` beside the others, each with a one-line comment citing this prompt.

### 2.4 Flag rules (`Application/AiDetection/AiScanFlagRules.cs`, pure, unit-tested)
On a completed scan, raise at most one flag of each type per track while an **open** flag of that type exists for it:
- `AiScanScoresHuman`: `Prediction == HumanMade` and `Confidence ≥ HumanScoreFlagConfidence`. Detail: `"Detector
  scored this track as human-made ({Confidence}% confidence, scan {ScanId}). Check for a re-upload of a real
  recording."` On an AI-only catalog this is a rights and impersonation signal (P5 queue), not a disclosure one.
- `AiVocalsDeclarationMismatch`: declared `VocalsMode == HumanVocals` and `VocalsAiProbability ≥
  VocalsMismatchThreshold`; or declared `SyntheticVocals` and `VocalsAiProbability ≤ (100 − threshold)`. Detail names
  the declared mode, the score and the scan id.
- No generator-mismatch flag (O7).
Detail text: ids and system wording only, never personal data (the `ModerationFlag.Detail` rule).

**Tests (P2).** Unit: requester idempotency; priority ordering; each flag rule including boundaries and the
"open flag exists" suppression; backoff timing. Integration (Testing, fake detector, real Redis and MySQL): an upload
through `HashOriginalJob` creates exactly one `Upload` scan, and a rejected duplicate creates none; the dispatcher
completes a scan and writes AD5 fields; quota exhaustion leaves the rest `Pending` and logs `throttled`; a 429 fake
sets the pause and the next run sends nothing; a permanent 400 fails without retry; not-configured keeps scans
pending; the sweep queues due tracks, skips in-scope tracks with a fresh scan, and skips out-of-scope statuses; a
`Running` row older than 10 minutes is recovered; each job writes exactly one Information line.

**Help:** no Help change (no user surface yet). **Benchmark:** Deezer's figure (85% of streams on fully AI tracks
deemed fraudulent) is why detection results feed the moderation queue rather than run silently; and per AD6, unlike
Traxsource, nothing is removed automatically.

Commit: `feat(ai-detection): scan on upload, throttled dispatcher, periodic rescan and mismatch flags`.

---

## P3. Read models and API

### 3.1 Contracts (`SynthCrate.Contracts/Responses/AiDetectionResponses.cs`)
```csharp
public record PublicAiDetectionResponse(
    string State,                 // "Scored" | "Inconclusive" | "NotScanned" | "Hidden"
    int? AiInvolvementPercent,    // only when State == "Scored"
    string? Verdict,              // "Human-made" | "Fully AI-generated" | "AI-generated, processed"
    string? LikelyGenerator,
    int? VocalsAiPercent,
    int? InstrumentalAiPercent,
    bool PartialAnalysis,         // analysed < duration (O5)
    int? AnalyzedSeconds,
    DateTime? ScannedAt,
    string? DetectorVersion);

public record CreatorAiDetectionResponse(
    PublicAiDetectionResponse Public,
    bool HiddenByAdmin,
    string? LatestStatus,         // status of the newest scan row, e.g. "Pending" while a rescan waits
    decimal? ProbabilityAi,
    decimal? Confidence,
    string? DeclaredGenerator,
    string? DeclaredVocals,
    bool ReviewRequestOpen,
    DateTime? NextRescanDue);

public record AdminAiScanResponse(/* every TrackAiScan column except VendorResponseJson, plus TrackTitle, TrackSlug, CreatorName */);
public record AiDetectionStatusResponse(
    bool Enabled, bool Configured, bool VendorTermsReviewed, string Vendor,
    int UsedToday, int LimitPerDay, int UsedThisMonth, int LimitPerMonth,
    int? VendorRemainingDaily, int? VendorRemainingMonthly, DateTime? PausedUntil,
    int Pending, int FailedLast7Days, int TracksInScope, int RescanIntervalDays,
    bool BacklogFitsInterval);    // (TracksInScope / RescanIntervalDays + recent daily uploads) ≤ LimitPerDay, and the same against the monthly limit
```
**Public state rules** (one mapper, `AiDetectionText.ToPublic`, unit-tested): no completed scan → `NotScanned`;
`Track.AiScoreHiddenReason` set → `Hidden` (no numbers); latest completed `Confidence < MinConfidenceToShowPublicly`
or `AiInvolvementPercent` null → `Inconclusive` (no numbers); otherwise `Scored`. Always use the **latest
completed** scan; a pending rescan never blanks the current result.

### 3.2 Endpoints
| Route | Policy / guard | Handler |
|---|---|---|
| `GET /api/v1/tracks/{slug}` (existing) | anonymous, `public-read` (unchanged) | `PublicTrackResponse` gains `PublicAiDetectionResponse AiDetection` (add as the last positional parameter; update `PublicTrackMapping.Map`; one extra query for the latest completed scan, `AsNoTracking`) |
| `GET /api/v1/creator/tracks/{id}/ai-detection` | `CreatorAndAbove` + `CatalogOwnershipGuard` | `GetCreatorAiDetectionQuery` |
| `POST /api/v1/creator/tracks/{id}/ai-detection/review-request` | `CreatorAndAbove` + guard + `EnsureNotSuspended`; rate limit: reuse the per-user `track-create` policy or add `ai-review-request` (1 per track per 24 h, enforced in the handler via the open flag) | `RequestAiReviewCommand` (P4) |
| `GET /api/v1/platform/ai-detection/status` | `AdminOnly` | `GetAiDetectionStatusQuery` |
| `GET /api/v1/platform/ai-detection/scans?status=&trackId=&page=` | `AdminOnly` | paged, 50 per page |
| `GET /api/v1/platform/ai-detection/scans/{id}` | `AdminOnly` | includes `VendorResponseJson` |
| `POST /api/v1/platform/tracks/{id}/ai-detection/rescan` | `AdminOnly` | `AdminRescanTrackCommand`, `IAuditableCommand` |
| `PUT /api/v1/platform/tracks/{id}/ai-detection/visibility` `{ hidden: bool, reason?: string }` | `AdminOnly` | `SetAiScoreVisibilityCommand`, `IAuditableCommand`; reason required (≤ 300) when hiding |

Put the creator routes in `CreatorCatalogEndpoints.cs`. Put the admin routes in a new `AiDetectionEndpoints.cs`
mapped beside `CatalogEndpoints`. Add the module row to the Feature Module Map in P8.

**Tests (P3).** Unit: every public-state branch; verdict wording; `BacklogFitsInterval` arithmetic. Integration:
public track includes `aiDetection` for a scored, an inconclusive, an unscanned and a hidden-score track, and the
hidden one carries no numbers; a hidden or draft track's page is still 404 (no leak through the new field); creator B
gets **404** on creator A's `ai-detection` GET and review-request POST; a listener gets 403 on creator routes;
creator and listener get 403 on every `/platform/ai-detection` route; admin rescan creates an `AdminRequest` scan and
an audit row; visibility hide/show writes audit rows and requires a reason to hide; a suspended creator's review
request is 403 (match the existing `EnsureNotSuspended` behaviour).

**Help:** no Help change yet (P5–P6 carry it). **Benchmark:** B2B back-office standard: every admin override is
audited and reversible (hide/show, rescan).

Commit: `feat(ai-detection): public, creator and admin read models and endpoints`.

---

## P4. Creator review request

`RequestAiReviewCommand(Guid TrackId)`: guard, `EnsureNotSuspended`, refuse with 409 if an open
`AiScanReviewRequested` flag exists for the track ("A review is already open for this track."), refuse with 422 if no
completed scan exists ("This track hasn't been scanned yet."). Create the flag (Detail: `"Creator asked for a review of
AI scan {ScanId}."`, **no free text** from the creator) and request an `AiScanReviewRequested`-triggered rescan
(`CreatorReviewRequest`). Audited (`IAuditableCommand`, action `AiDetection.ReviewRequested`).

**Tests.** Unit: 409 and 422 paths; flag detail has no user text. Integration: covered in P3 plus "flag appears in
the admin flags list".

**Help:** carried by P5's creator article. **Benchmark:** Traxsource promises a rebuttal process and admits detection
is imperfect; Ditto asks for production evidence and reviews within 7 days. **Divergence:** no evidence upload in
this run (`docs/specs/report-evidence-attachments.md`, F16); the admin reviews the scan and can hide the score.

Commit: `feat(ai-detection): creators can ask for a review of a scan`.

---

## P5. Public and creator UI

### 5.1 Public: `AiDetectionPanel` (`features/tracks/components/AiDetectionPanel.tsx`)
**The only edit to `PublicTrackPage.tsx`:** render `<AiDetectionPanel detection={track.aiDetection} />` directly
after `{track.provenance && <ProvenancePanel … />}`. Nothing else in that file.

Content by state (strings are final until Marketing says otherwise, O8):
- **Scored:** heading "AI detection". Large figure "{n}% AI involvement" with a horizontal meter (`role="meter"`,
  `aria-valuenow`, `aria-valuemin=0`, `aria-valuemax=100`, `aria-label="AI involvement {n} percent"`; colour plus text,
  never colour alone; contrast AA in both colour schemes). Lines: "Verdict: {verdict}" · "Likely generator: {g}"
  (when present) · "Vocals: {v}% AI · Instrumental: {i}% AI" (only parts present). Footer: "Automated estimate by SH
  Labs, scanned {date}{, based on the first m:ss}. It can be wrong." plus the link "What this means" →
  Help article `listener-ai-detection-score`. `data-tour="listener-ai-score"` on the panel.
- **Inconclusive:** "AI detection: inconclusive. The detector wasn't confident enough to give a number." Same footer
  link.
- **NotScanned:** "AI detection: not scanned yet." Link.
- **Hidden:** "AI detection: the score for this track is under review." Link.
Remember the panel loads with the track query, so it has no separate loading state; the page's states cover it. Test
all four states, the meter's accessible name, and the 360 px layout.

### 5.2 Fix the now-false sentence
`ProvenanceBadge.tsx` line 36: replace with `Declared by the creator.` (the AI detection panel below now covers
detection).

### 5.3 Creator: `CreatorAiDetectionPanel` on `CreatorTrackPage.tsx`
RTK Query `useGetCreatorAiDetectionQuery(trackId)` in `tracksApi.ts` (tag `AiDetection`, id = track id;
`requestAiReview` invalidates it). Shows:
- the same public block;
- "Declared: {generator}, {vocals}" beside "Detected: {likely generator}, vocals {v}% AI";
- the raw probability and confidence (labelled "Detector certainty that the track is AI" and "Detector confidence");
- status chip (Pending → "Scan queued", Running → "Scanning", Failed → plain reason);
- "Next automatic rescan: {date}";
- when hidden: "An admin hid this score from your public page while it's reviewed.";
- the "This score is public on your track page." note;
- the button **Ask for a review** (`AlertDialog`: "Ask an admin to review this AI scan? The track is scanned again and
  an admin looks at the result. Your public page keeps showing the current score until then."). Disabled with
  explanation when a review is open or there is no completed scan.
Loading, error (Try again), empty ("Not scanned yet: scans run within minutes of upload when detection is
configured.") states. `data-tour="creator-ai-detection-panel"`. `LiveAnnouncement` on request result.

### 5.4 Types
`tracks.types.ts`: `PublicAiDetection`, `CreatorAiDetection` interfaces matching §3.1 (string unions for `state`
and `verdict`; no `any`); `PublicTrack.aiDetection: PublicAiDetection`. Update test fixtures that build a
`PublicTrack`.

**Tests (P5).** Frontend: four public states; creator panel loading/error/empty/hidden/pending/failed; review dialog
confirm and cancel; disabled reasons; the badge no longer says "does not run AI detection"; snapshot-free assertions
by role and text. Playwright: a creator uploads (mocked API), sees "Scan queued", then a scored result after
refetch; a guest sees the public panel on `/track/{fixture}` in both colour schemes.

**Help sync (exact).**
1. `frontend/src/features/help/helpContent.ts`:
   - **New** `listener-ai-detection-score`, roles `EVERYONE`, title "What the AI involvement percentage means".
     Summary: SynthCrate scans every track with an automated AI-music detector (SH Labs) and shows how much of the
     track sounded AI-generated. Steps: where the panel is; what the percentage measures (share of 10-second sections
     that scored as AI) and what it doesn't (not a quality score, not a certainty); verdict and likely generator;
     "inconclusive", "not scanned yet", "under review"; tracks over five minutes are scored on the first five.
     Tips: detectors can be wrong, especially on mastered or processed audio; tracks are rescanned about every 30
     days as the detector improves; think it's wrong? report the track (`listener-report-content`). Related:
     `listener-ai-labels`, `listener-report-content`.
   - **Edit** `listener-ai-labels`: replace the tip ending "SynthCrate does not run AI detection." with "The creator
     declares this information and confirms the track doesn't impersonate a real artist. Separately, an automated
     detector estimates how much of the track is AI; see \"What the AI involvement percentage means\"." Add
     `listener-ai-detection-score` to `relatedArticleIds`.
   - **New** `creator-ai-detection`, roles `CREATORS`, route `/creator/tracks`, title "Your track's AI detection
     result". Steps: when scans run (minutes after upload; automatic rescans); where to see it; what is public; how to
     ask for a review and what happens next. Tips: a declared "human vocals" track that scores as AI vocals, or a track
     that scores as human-made, is reviewed by an admin. Nothing is removed automatically. Related:
     `creator-ai-provenance`, `listener-ai-detection-score`.
   - **Edit** `creator-ai-provenance`: add the tip "After upload, an automated detector scans the audio and shows an
     AI involvement percentage on your public page. See \"Your track's AI detection result\"." Add the related id.
2. `frontend/public/user-manual/index.html`: new sections `#listener-ai-detection-score` (`data-role="everyone"`) and
   `#creator-ai-detection` (`data-role="creator"`) with the same text; edit the callout at line ~521 to the new tip
   text; add the new entries to the manual's table of contents in the same order as `helpContent.ts`.
3. Tours: `listenerTour.ts`: add after "Report a problem" a step targeting `[data-tour="listener-ai-score"]` ("AI
   detection": "How much of this track an automated detector found to be AI. It's an estimate and can be wrong.")
   with the existing "on a track page only; elsewhere the tour skips this step" comment. `creatorTour.ts`: add a
   step targeting `[data-tour="creator-ai-detection-panel"]` after the public-page step ("AI detection": "Your
   track's scan result, which is also public. Think it's wrong? Ask for a review.").

**Benchmark note.** The labels Traxsource shows (Human-Made, AI-Assisted, plus inconclusive and not-scanned states)
are the closest peer pattern. SynthCrate keeps the inconclusive and not-scanned states and adds the number (AD2,
divergence recorded).

Commit: `feat(ai-detection): public AI involvement panel and creator scan view`.

---

## P6. Admin UI

### 6.1 `AiDetectionAdminPage` at `/platform/ai-detection` (`features/platform/components/` or `features/tracks/components/`, matching where `AiGeneratorsAdminPage` lives)
- Nav item in `layouts/AdminLayout.tsx` after "AI Provenance": label "AI Detection", icon from `lucide-react`
  already used in the repo (e.g. `ScanSearch` if present in the installed version, else `Radar`; check the installed
  icon list, no package change), `tourId: "admin-ai-detection-nav"`. Route in `frontend/src/app/router.tsx` behind
  the admin guard used by the neighbouring routes.
- **Status card:** enabled/configured, vendor, today and month usage against limits, vendor-reported remaining,
  paused-until, pending count, failed in 7 days, tracks in scope, interval, and **"Backlog fits the rescan
  interval: yes/no"** with a one-line explanation when no ("At the current limit, a full rescan takes about {d}
  days. Raise the plan limit or lengthen AiDetection:RescanIntervalDays.").
- **Launch checklist banner** when `VendorTermsReviewed` is false: "Before launch: Legal must review SH Labs' data
  terms (retention, deletion, training on uploads). Creators' audio is sent to SH Labs for every scan." Not
  dismissible. (AD7.)
- **Scans table** (`DataTable` with `mobileCard`): track (link), trigger, status, involvement, verdict, confidence,
  generator, requested/completed. Filter by status. Row → drawer with all fields and the raw JSON in a `<pre>`
  (scrollable, monospace, copy button).
- **Row actions:** "Rescan now" (confirm: "Queue a new scan for this track? It uses one request from today's
  quota.") and "Hide public score" / "Show public score" (hide requires a reason, confirm: "Hide the AI score on
  this track's public page? The creator still sees it.").
- Loading/error/empty ("No scans yet. New uploads are scanned within minutes when detection is configured.").

### 6.2 Moderation flags tab
`ModerationQueuePage.tsx` `FlagsTab`: replace raw `{f.type}` with a label map in `moderation.types.ts`
(`FLAG_TYPE_LABELS: Record<ModerationFlagType, string>`, covering the four existing types and the three new ones:
"Scores as human-made", "Vocals don't match the declaration", "Creator asked for an AI review"). For
`targetType === "Track"`, add a link "Open AI scan" → `/platform/ai-detection?trackId={id}`.

**Tests (P6).** Frontend: status card (configured, not configured, paused, backlog does not fit), banner shown and
hidden by flag, table loading/error/empty, both confirmations (confirm and cancel), hide requires reason, flag labels
for all seven types. Integration covered in P3.

**Help sync (exact).**
1. `helpContent.ts`: **new** `admin-ai-detection`, roles `[Admin]`, route `/platform/ai-detection`, title "Monitor
   AI detection and handle disputed scores". Steps: read the status card; what "backlog fits" means; open a scan;
   rescan; hide or show a public score; where the three new flags appear. Warnings: "Creators' audio is sent to SH
   Labs for every scan; Legal must review their data terms before launch." Tips: limits and thresholds are
   configuration; every rescan and hide/show is in the audit log. Related: `admin-moderation-queue`,
   `admin-ai-provenance`, `admin-audit-log`. **Edit** `admin-moderation-queue`: in the Flags step, extend the list
   to "duplicate audio, a protected-name match, repeat strikes, a reporter whose reports keep being dismissed, a track
   that scores as human-made, vocals that don't match the declaration, and a creator's request to review an AI
   scan". Add `admin-ai-detection` to its related ids.
2. `user-manual/index.html`: new `#admin-ai-detection` (`data-role="admin"`); edit the Flags step in
   `#admin-moderation-queue` to match; table of contents.
3. `adminTour.ts`: add after the "AI provenance" step: target `[data-tour="admin-ai-detection-nav"]`, title "AI
   detection", body "Scan results for every track, quota and backlog, and controls to rescan or hide a disputed
   public score."

**Benchmark note.** This follows the B2B back-office standard: a moderation queue fed by system signals, audited
overrides, and usage against plan limits visible to the operator.

Commit: `feat(ai-detection): admin detection page and labelled moderation flags`.

---

## P7. Accessibility and end-to-end pass
Audit every new view with the project's existing a11y test helpers (see `c15faee test(a11y)` for the pattern): meter
semantics, focus return after dialogs, 44 px targets, 320 px and 360 px widths, both colour schemes, no colour-only
meaning. Add Playwright: admin rescans and hides a score, and the guest view switches to "under review".

**Help:** no further change (P5/P6 carry it); verify every new `data-tour` target exists. **Benchmark:** WCAG 2.1 AA,
same as the risk-areas a11y audit.

Commit: `test(ai-detection): accessibility audit and end-to-end flows`.

---

## P8. Close
1. `docs/claude/architecture.md`:
   - Decisions Log rows for AD1–AD8, dated 2026-11-28, decided by Phi (AD5 and AD8: "Consultation recommendation,
     accepted by Phi"). AD2's row carries the benchmark divergence sentence. **Mark D11d superseded for detection**
     (classification stays not computed).
   - Feature Module Map row "AI detection": endpoints, `Application/AiDetection`, the jobs, adapters, frontend files,
     guard notes.
   - Hangfire table: `AiDetectionDispatchJob` every minute, `AiDetectionRescanSweepJob` daily 03:45, always on (gated
     by `AiDetection:Enabled`).
2. `docs/specs/ai-detection-vendor.md`: status → "built (SH Labs), 2026-11-28"; replace "Not shown publicly as a
   verdict" with the AD2 decision and its mitigations; keep the options section as history.
3. New `docs/specs/ai-detection-soundpatrol.md` (§6).
4. `docs/claude/backend.md`: one paragraph on the AI detection pipeline and the "never log the presigned URL" rule.
5. Run report: what was built, deviations, O1–O8 with what was used, test counts against baseline, every Help surface
   changed, local verify commands (below), known gaps.
6. **Local verify (for Phi, in the report):** put a dev R2 bucket and `SHLABS_API_KEY` in `.env`; start with the run
   skill; upload a 30 s+ track as a creator; within about a minute the creator page shows a result; the public page
   shows the panel; `/platform/ai-detection` shows usage 1/500.

**Help:** verify every article id added or edited exists in both `helpContent.ts` and the manual, and the tour
targets render. **Benchmark:** none (close).

Commit: `docs(ai-detection): decisions, module map, specs and run report`.

---

## 6. "Do not build blind": full spec, explicitly not built

Write each as `docs/specs/<name>.md` (one page: question, options, recommendation, what this run stubbed, owner). Do
not add the vendor, library or code.

| Spec | Notes |
|---|---|
| `ai-detection-soundpatrol.md` | Second vendor via `IAiMusicDetector`. SoundPatrol "Provenance" detects 16+ generators and attributes models; its fingerprinting targets unlicensed use, covers and derivatives, so it may also serve F9 (near-duplicates) and impersonation. No public API, pricing or data terms: needs a sales contact. Options: second opinion on disputed scans only; consensus of both; replace SH Labs. Recommendation: second opinion on `AiScanScoresHuman` and review requests first. Owner Phi, Finance for cost. |
| Generator-name mapping (inside the SoundPatrol spec or `ai-classification-rule.md`) | O7: map vendor generator names to `AiGenerator` slugs to flag a declared-vs-detected generator mismatch. |
| Public score on cards and in structured data | O3: list the trade-offs (search snippets lag corrections; schema.org has no property). |

---

## 7. Final self-check (all must be true; tick in the run report)
- [ ] `dotnet build -c Release` clean (no new warnings by code); `dotnet format --verify-no-changes` clean.
- [ ] Unit, integration, frontend (`tsc -b`, lint 0 errors, tests) and Playwright green; counts ≥ baseline plus new.
- [ ] No package added or removed (`git diff main -- '*.csproj' frontend/package.json frontend/pnpm-lock.yaml` empty).
- [ ] No do-not-touch drift: `git diff main --stat` shows nothing under §3's paths except the single
      `PublicTrackPage.tsx` insertion and the `ProvenanceBadge.tsx` line.
- [ ] `git diff main | grep -iE "shlabs.*key|x-api-key.*[a-z0-9]{16}|apikey\"\s*:\s*\"[^\"]+"` finds no secret
      value; `appsettings.json` `ApiKey` is `""`.
- [ ] No log line contains a presigned URL, the key or a request body (grep the new code for `Log` calls; the
      adapter logging test passes).
- [ ] Every new endpoint has `.RequireAuthorization(...)` and a validator; the ownership 404 tests exist.
- [ ] Each new job writes exactly one Information line per run.
- [ ] Every new view has loading, error and empty states and works at 360 px.
- [ ] Help updated in all three places for P5 and P6; no remaining "does not run AI detection" anywhere
      (`git grep -n "does not run AI detection"` returns nothing).
- [ ] Decisions Log, Module Map, Hangfire table, specs and run report written.

## 8. Final deliverable
Files written or updated: as listed per phase, plus `docs/claude/run-report-ai-detection-2026-11-28.md`. Commits as
given per phase on `feat/ai-detection`. If a single squash message is needed:

```
feat(ai-detection): scan every track with SH Labs and show a public AI involvement score

Adds a vendor-neutral detection port with an SH Labs adapter, a throttled dispatcher, a periodic catalog
rescan, mismatch flags for the moderation queue, a public AI involvement panel, a creator review request,
and an admin detection page. Detection never gates, removes or ranks anything. Legal review of the
vendor's data terms is recorded as a launch blocker.

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_018TA9XmDnBdypDfnLk7U7Ni
```
