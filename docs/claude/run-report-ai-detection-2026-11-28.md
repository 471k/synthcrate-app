# Run report: AI music detection with SH Labs — 2026-11-28

**Prompt:** `docs/claude/overnight-prompt-ai-detection-2026-11-28.md` · **Branch:** `feat/ai-detection` (from `main`
at `aa06be9`, the local merge of `feat/public-catalog-ux`) · **Decisions:** F10 closed, AD1–AD8; D11d superseded for
detection · **Run by:** Claude Code, unattended, as stage 3 of `overnight-runbook-2026-11-28.md`.

## Progress

- [x] P0 Gates
- [x] P1 Domain, persistence, configuration, vendor port
- [x] P2 Scan requests, dispatcher, rescan sweep
- [x] P3 Read models and API
- [x] P4 Creator review request
- [x] P5 Public and creator UI
- [x] P6 Admin UI
- [x] P7 Accessibility and end-to-end pass
- [x] P8 Close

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

## P2: Scan requests, dispatcher, rescan sweep — done

- `AiScanRequester` (`Application/AiDetection/AiScanRequests.cs`): returns the open scan (pending or running, including
  one added earlier in the same unit of work), else adds a `Pending` row for the caller to save.
- `HashOriginalJob`: takes `IAiScanRequester` and `IOptions<AiDetectionOptions>`; on the success path only, while
  `Enabled`, it requests an `Upload` scan **before** `processing.SubmitAsync`, inside the same `SaveChangesAsync`;
  outcome string gains ", AI scan requested"; XML summary updated. The rejection and skip paths request nothing.
- `AiDetectionDispatchJob` (`Infrastructure/Jobs/AiDetectionJobs.cs`, every minute, `[DisableConcurrentExecution(120)]`):
  disabled → one line "disabled"; detector not configured or `NullR2Service` → one line "not configured, {Pending}
  pending"; recovers `Running` rows older than 10 minutes; takes up to `Limits.PerMinute` due scans by priority then
  request time; skips a track that is gone or has no original (`original_missing`); reserves quota (stops when refused);
  `Start` + save; presigns for `PresignedUrlTtlMinutes`; calls the detector; applies the outcome (`Complete` + vendor
  usage + flag rules; `FailPermanent`; `FailRetryable` with the vendor's wait or 2^attempts minutes); saves after each
  scan. A 429 sets the Redis pause (the vendor's wait, else one minute) and ends the run. A presign or detector
  exception is a retryable `vendor_error`. One line in the prompt's exact template.
- `AiDetectionRescanSweepJob` (daily 03:45 UTC): queues `Rescan` for in-scope tracks (O6: `Published`/`Processed`, with
  an original, not soft-deleted) whose latest completed scan is older than `RescanIntervalDays` or which have none,
  and that have no open scan; batches of 500 (each saved batch drops out of the next query, so no cursor is needed);
  one line in the prompt's template. Both jobs registered in `Program.cs` with a comment citing this prompt.
- `AiScanFlagRules` (pure): `AiScanScoresHuman` (human-made at ≥ `HumanScoreFlagConfidence`) and
  `AiVocalsDeclarationMismatch` (declared human vocals with vocals AI ≥ threshold, or declared synthetic with ≤ 100 −
  threshold); at most one per type while an open one exists; ids and system wording only; no generator flag (O7).
  `AiDetectionBackoff.NextAttempt` holds the retry timing.
- Tests: unit `AiScanRulesTests` (requester idempotency incl. unsaved requests, flag boundaries both sides, suppression,
  non-completed scans, detail wording, backoff), `HashOriginalJobTests` (+2: one `Upload` scan on success, none while
  disabled; the duplicate-rejection test now also asserts no scan). Integration `AiDetectionJobTests` (9: upload → one
  scan and a rejected duplicate → none; completion with AD5 fields and priority order; quota exhaustion leaves the rest
  pending and logs "throttled"; a 429 pauses and the next run calls nothing; a permanent 400 fails without retry; not
  configured keeps scans pending; disabled; a stuck scan recovered and run; a vocals-mismatch flag; the sweep queues due
  tracks and skips fresh, hidden and original-less ones; each job one Information line).
- **Deviation:** the integration tests use an in-memory `IAiDetectionQuota` with the Redis store's rules (no Redis in
  the suite or CI; the Redis store has its own unit tests). Tests close leftover open scans in the shared database
  before running the dispatcher, so each sees only its own rows.

**Help:** no Help change (no user surface yet).

## P3: Read models and API — done

- Contracts `AiDetectionResponses.cs`: `PublicAiDetectionResponse`, `CreatorAiDetectionResponse`,
  `AdminAiScanResponse`, `AdminAiScanDetailResponse`, `AdminAiScanPageResponse`, `AiDetectionStatusResponse`; request
  `SetAiScoreVisibilityRequest`.
- **Additive fields beyond §3.1** (each needed by a §P5/§P6 requirement): `CreatorAiDetectionResponse.LatestFailureCode`
  (the "Failed → plain reason" chip) and `HasCompletedScan` (the "no completed scan" disabled reason);
  `AdminAiScanResponse.ScoreHidden` / `ScoreHiddenReason` (the Hide/Show row action); `AiDetectionStatusResponse.FullRescanDays`
  (the "a full rescan takes about {d} days" line).
- `AiDetectionText` (`Application/AiDetection/AiDetectionText.cs`): the one public-state mapper `ToPublic` (latest
  completed scan; NotScanned → Hidden → Inconclusive → Scored, in that order; Hidden and NotScanned carry no numbers
  and no date; Inconclusive carries the scan date and detector version but no numbers), `Verdict` wording, and
  `Backlog` (daily need = tracks in scope / interval + the last week's daily upload rate ≤ per-day limit, and the same
  over 30 days against the monthly limit; full-rescan days = tracks / spare daily capacity).
- `GET /api/v1/tracks/{slug}` (anonymous, `public-read`, unchanged): `PublicTrackResponse` gains `AiDetection` as its
  last positional parameter; `PublicTrackMapping.Map` takes it; one extra `AsNoTracking` query for the latest completed
  scan. The admin's hide reason is never public.
- Queries and commands (`Application/AiDetection/AiDetectionQueries.cs`), each with a validator:
  `GetCreatorAiDetectionQuery` (ownership guard, 404 for others; shows the creator the score even when hidden, with
  `HiddenByAdmin`), `GetAiDetectionStatusQuery`, `ListAiScansQuery` (newest first, 50 a page, status and track filters),
  `GetAiScanQuery` (with the stored response), `AdminRescanTrackCommand` (audited `AiDetection.RescanRequested`;
  returns the open scan when one exists), `SetAiScoreVisibilityCommand` (audited `AiDetection.ScoreHidden` /
  `AiDetection.ScoreShown`; reason required and ≤ 300 to hide). `IAiDetectionReadiness` (Infrastructure:
  key set **and** storage not `NullR2Service`) feeds the status card's "configured".
- Endpoints: `GET /api/v1/creator/tracks/{id}/ai-detection` in `CreatorCatalogEndpoints` (`CreatorAndAbove`); new
  `AiDetectionEndpoints.cs` (`AdminOnly` group) with the five admin routes, mapped beside `CatalogEndpoints`. No new
  anonymous route.
- Tests: unit `AiDetectionTextTests` (every state branch incl. a pending scan, the confidence boundary, no windows,
  partial analysis, verdict wording, backlog fits / does not fit on the daily and monthly limits, full-rescan days).
  Integration `AiDetectionEndpointTests` (scored, inconclusive, unscanned and hidden public states, a pending rescan
  does not blank a score, the hidden one has no numbers and no reason in the JSON; hidden and draft tracks still 404;
  creator view for the owner, 404 for another creator, 403 for a listener, 200 for an admin; every `/platform/ai-detection`
  route 403 for a creator and a listener, 401 anonymous; admin rescan creates an `AdminRequest` scan and an audit row,
  404 for a missing track; hide needs a reason (422 without one or over 300), hide/show write two audit rows; status
  card and scan list/detail answer, unknown status filter 422).

**Help:** no Help change yet (P5–P6 carry it).

## P4: Creator review request — done

- `RequestAiReviewCommand` (`Application/AiDetection/AiDetectionQueries.cs`): ownership guard (404), `EnsureNotSuspended`
  (403), 409 "A review is already open for this track." while an `AiScanReviewRequested` flag is open, 422 "This track
  hasn't been scanned yet." before the first completed scan; raises the flag with the detail "Creator asked for a review
  of AI scan {ScanId}." (no creator text) and queues a `CreatorReviewRequest` rescan (priority 1); audited
  `AiDetection.ReviewRequested`.
- `POST /api/v1/creator/tracks/{id}/ai-detection/review-request` in `CreatorCatalogEndpoints`: `CreatorAndAbove`, the
  per-user `track-create` rate limit reused (the prompt's first option), answers 202.
- **Reading taken:** "1 per track per 24 h, enforced in the handler via the open flag" is implemented as one open review
  per track (the flag stays open until an admin resolves it), plus the per-user rate limit. A second request after an
  admin resolves the flag is allowed at once.
- Tests: unit `RequestAiReviewTests` (flag wording and queued rescan, 409, 422 with no flag). Integration (in
  `AiDetectionEndpointTests`): another creator 404, a listener 403, unscanned 422, first request 202, second 409; the flag
  appears in the admin flags list (`GetModerationFlagsQuery`) with no creator text; a `CreatorReviewRequest` scan is
  pending; an audit row; the creator view shows the open review while the public result stays "Scored"; a suspended
  creator gets 403.

**Help:** carried by P5's creator article.

## P5: Public and creator UI — done

- `features/tracks/components/AiDetectionPanel.tsx`: the four states with the §5.1 strings exactly; the scored state
  has the figure, a `role="meter"` bar (`aria-valuenow/min/max`, `aria-label="AI involvement {n} percent"`; the number
  is always in text too), verdict, likely generator, the stem line with only the parts present, and the footer
  "Automated estimate by SH Labs, scanned {date}{, based on the first m:ss}. It can be wrong." `data-tour="listener-ai-score"`
  on every state. The bar width is the one inline style (a runtime percentage; the same exception as `BillingPage`).
- **Reading taken:** "What this means → Help article `listener-ai-detection-score`" links to
  `/user-manual/index.html#listener-ai-detection-score`. Public pages have no Help menu and no in-app article URL
  exists; the manual's anchors are the article ids and need no account.
- `PublicTrackPage.tsx`: the single insertion `<AiDetectionPanel detection={track.aiDetection} />` after the provenance
  panel (plus its import line).
- `ProvenanceBadge.tsx`: the panel's footer is now "Declared by the creator."
- `CreatorAiDetectionPanel.tsx` on `CreatorTrackPage.tsx` (its own card): loading, error with Try again, empty ("Not
  scanned yet: scans run within minutes of upload when detection is configured."), the public block (shown even when
  hidden), the hidden note, the status chip (Scan queued / Scanning / a plain reason per failure code), declared beside
  detected, the two raw figures with their labels, next automatic rescan, "This score is public on your track page.",
  and **Ask for a review** behind an `AlertDialog` with the exact text; disabled with a reason while a review is open
  or before the first completed scan; `LiveAnnouncement` on success; `data-tour="creator-ai-detection-panel"`.
- `tracksApi.ts`: `getCreatorAiDetection` (tag `AiDetection`, id = track id) and `requestAiReview` (invalidates it).
  `tracks.types.ts`: `PublicAiDetection`, `CreatorAiDetection` (string unions for state, verdict and scan status, no
  `any`); `PublicTrack.aiDetection`.
- Fixtures that build a `PublicTrack` updated: `TrackPages.test.tsx`, `e2e/accessibility.spec.ts` (scored, so axe scans
  the panel in both colour schemes), `e2e/risk-areas-a11y.spec.ts`, `e2e/risk-areas-flows.spec.ts` (not scanned).
- Tests: vitest `AiDetectionPanels.test.tsx` (scored with meter name and values, partial analysis, missing parts, the
  three other states with no number, the tour target, the badge no longer says "does not run AI detection", creator
  loading/error/empty/hidden/pending/failed, declared vs detected and raw figures, the review dialog cancel and
  confirm, disabled reasons, the announcement); `listenerTour.test.ts` expects the new step. Playwright
  `e2e/ai-detection.spec.ts`: a creator sees "Scan queued", then the scored result after a refetch (reload), axe clean;
  a guest sees the public panel with its meter and Help link, axe clean (both colour-scheme projects).

**Help sync (all three places):**
- `helpContent.ts`: new `listener-ai-detection-score` (EVERYONE) and `creator-ai-detection` (CREATORS, route
  `/creator/tracks`) with the steps and tips §P5 lists; `listener-ai-labels` tip now reads "…Separately, an automated
  detector estimates how much of the track is AI; see \"What the AI involvement percentage means\"." with the new
  related id; `creator-ai-provenance` gains the detection tip and the related id.
- `user-manual/index.html`: sections `#listener-ai-detection-score` (`data-role="everyone"`) and `#creator-ai-detection`
  (`data-role="creator"`) with the same text, placed after the articles they follow in `helpContent.ts`; the callout
  edited; Related links; both added to the table of contents in the same order.
- Tours: `listenerTour.ts` step after "Report a problem" on `[data-tour="listener-ai-score"]` (track page only);
  `creatorTour.ts` step after the public-page step on `[data-tour="creator-ai-detection-panel"]`.
- `git grep -n "does not run AI detection"` returns nothing.

## P6: Admin UI — done

- `features/tracks/components/AiDetectionAdminPage.tsx` (beside `AiGeneratorsAdminPage`) at `/platform/ai-detection`,
  routed under the admin guard next to `ai-provenance`; nav item "AI Detection" after "AI Provenance" in
  `layouts/AdminLayout.tsx` with `ScanSearch` (present in the installed lucide-react) and
  `tourId: "admin-ai-detection-nav"`.
- Status card: enabled/configured, vendor, today and month usage against limits, vendor-reported remaining,
  paused-until, pending, failed in 7 days, tracks in scope, interval, "Backlog fits the rescan interval: Yes/No" with
  the §6.1 sentence when no (using `fullRescanDays`; when uploads alone use the whole daily limit it says so).
- Launch banner while `VendorTermsReviewed` is false, exact text, not dismissible (AD7).
- Scans table: `DataTable` with `mobileCard`; track (link to its public page), trigger, status, involvement, verdict,
  confidence, generator, requested, completed; status filter; a `?trackId=` filter (from the flags link) with "Show all
  tracks"; paging. "Details" opens a `Sheet` drawer with every stored field and the raw JSON in a scrollable monospace
  `<pre>` with a Copy button.
- Row actions: "Rescan now" (`AlertDialog`: "Queue a new scan for this track? It uses one request from today's
  quota.") and "Hide public score" / "Show public score" (hide needs a reason ≤ 300, `AlertDialog`: "Hide the AI score
  on this track's public page? The creator still sees it."). `LiveAnnouncement` on each result. Loading, error (Try
  again) and empty ("No scans yet. New uploads are scanned within minutes when detection is configured.") states.
- **Reading taken:** "Row → drawer" is a "Details" button per row, not a clickable row: `DataTable` deliberately has no
  `onRowClick` (a row only a mouse can open is the defect it was built to prevent).
- Moderation `FlagsTab`: `FLAG_TYPE_LABELS: Record<ModerationFlagType, string>` in `moderation.types.ts` (all seven
  types; an unknown type shows as sent) replaces the raw `{f.type}`; a Track flag gets "Open AI scan" →
  `/platform/ai-detection?trackId={id}`.
- `tracksApi.ts`: `getAiDetectionStatus`, `getAiScans`, `getAiScan`, `rescanTrack`, `setAiScoreVisibility` (tag `AiScans`).
- Tests: vitest `AiDetectionAdminPage.test.tsx` (status card configured, not configured, paused, backlog does not fit;
  banner shown and hidden by the flag; table loading, error and empty; drawer with the raw response; rescan confirm and
  cancel; hide needs a reason, cancel sends nothing, confirm sends it; show; labels for all seven flag types).
  Integration covered in P3.

**Help sync (all three places):**
- `helpContent.ts`: new `admin-ai-detection` (`[Admin]`, route `/platform/ai-detection`) with the steps, the warning and
  the tips §6 lists; `admin-moderation-queue`'s Flags step extended to the seven signals in the prompt's wording, and
  `admin-ai-detection` added to its related ids.
- `user-manual/index.html`: `#admin-ai-detection` (`data-role="admin"`; the warning uses the manual's existing
  "Note:" warn callout), the Flags step edited, Related links, table of contents.
- `adminTour.ts`: a step after "AI provenance" on `[data-tour="admin-ai-detection-nav"]` with the given title and body.

## P7: Accessibility and end-to-end pass — done

Audited with the project's existing helpers (axe-core with the WCAG 2.1 A/AA tags, both colour-scheme projects, as
`accessibility.spec.ts` and `risk-areas-a11y.spec.ts` do), plus focus, target-size and width checks.

**Found and fixed:**
1. **Focus was not returned after closing a confirmation.** The new `AlertDialog`s open from row buttons, not an
   `AlertDialogTrigger`, so Radix had no trigger to focus on close and focus fell to `<body>`. Both pages now remember
   the opener and restore focus in `onCloseAutoFocus` (`AiDetectionAdminPage`, `CreatorAiDetectionPanel`). The
   existing `AiGeneratorsAdminPage` uses the same controlled pattern and probably has the same gap; it is outside this
   run's scope and listed under known gaps.
2. **The "What this means" link was a 16 px inline target.** It now sits on its own line with the project's 44 px
   minimum height (`inline-flex min-h-11`).
3. **The signed-out public header overflowed a 360 px screen by 16 px** (every public catalog page, so the track page
   too; 1 px at 375). It was there before this run: WCAG reflow is judged at 320 px, where the wordmark already hides.
   The wordmark now hides below 400 px instead of 360 (`PublicPageHeader.tsx`, one class and its comment; the pen
   mark keeps the link named and visible). Overflow measured 0 at 320, 359, 360, 375, 390 and 420.

**Checked and passing:** the meter's role, value range and accessible name; no colour-only meaning (the number is always
in text beside the bar; the hidden/inconclusive states have no bar); 44 px targets on every new button and link; no
sideways scroll at 320 and 360 px on the public panel and the admin page; axe clean on the public panel (scored and
under review), the creator panel, the admin page with its banner and table, and the rescan confirmation, in light and
dark.

**Playwright (`e2e/ai-detection.spec.ts`, now 5 tests × 2 projects):** the P5 creator and guest tests; an admin rescans
(cancel returns focus to the button; confirm queues it), hides a score (a reason is required), sees "Show public score",
and the guest page then says "AI detection: the score for this track is under review." with no meter; the 320 px and
360 px width passes. The header change was re-run against `public-page-breakpoints`, `accessibility` and
`mobile-header` (88 runs, green).

**Help:** no further change; every new tour target exists (`listener-ai-score` on the panel in every state,
`creator-ai-detection-panel` on the creator panel, `admin-ai-detection-nav` via `SidebarNav`'s `data-tour={tourId}`).

## P8: Close — done

- `docs/claude/architecture.md`: Decisions Log rows **AD1–AD8** (2026-11-28; AD5 and AD8 "Consultation recommendation,
  accepted by Phi"; AD2 carries the benchmark divergence and its mitigations); **D11d marked superseded for detection**
  (classification still not computed); Feature Module Map row "AI detection"; Hangfire table rows for
  `AiDetectionDispatchJob` (every minute) and `AiDetectionRescanSweepJob` (daily 03:45), always on, gated by
  `AiDetection:Enabled`.
- `docs/specs/ai-detection-vendor.md`: status "built (SH Labs), 2026-11-28"; "not shown publicly as a verdict" replaced
  by the AD2 decision and its mitigations; the rest kept as history.
- New `docs/specs/ai-detection-soundpatrol.md` (second vendor; includes the O7 generator-name mapping) and
  `docs/specs/ai-detection-public-score-surfaces.md` (O3: cards and structured data). The §6 table names no file for
  the third spec; that name is this run's choice.
- `docs/claude/backend.md`: "AI detection pipeline" paragraph with the never-log-the-presigned-URL rule.
- **Found by the final run, fixed:** `ClockReadRatchetTests` caught a direct clock read in the adapter's `Retry-After`
  date handling; the adapter now takes `TimeProvider`.

## Open decisions: what this run used (O1–O8)

| # | Used | Owner |
|---|---|---|
| O1 SH Labs plan | Limits are configuration, defaulting to Verified (free): 10/min, 500/day, 10,000/month. The admin page shows whether the backlog fits | Finance |
| O2 SH Labs data terms; uploader disclosure | AD7 launch blocker, banner on the admin page; nothing blocked. P0 notes the 23 Nov 2026 privacy policy (audio discarded, no training) and the terms' "sole basis" clause | **Legal** |
| O3 Score on cards / structured data | Track page only; spec `ai-detection-public-score-surfaces.md` | Phi |
| O4 Thresholds | `ChunkAiThreshold` 50, `MinConfidenceToShowPublicly` 60, `HumanScoreFlagConfidence` 80, `VocalsMismatchThreshold` 85 — engineering placeholders in configuration | Phi / Product |
| O5 Tracks over 300 s | Scored on the first 5:00; the page says "based on the first m:ss" when analysed < duration; no stitching | Product |
| O6 Rescan scope | `Published` and `Processed` tracks with an original; not `Failed`, `TakenDown`, `Hidden`, soft-deleted or original-less | Phi |
| O7 Generator mapping | Not built; declared and detected shown side by side; spec in `ai-detection-soundpatrol.md` | Phi |
| O8 Public wording | The §P5 strings exactly; Marketing owns the final copy (also listed in `copy-placeholders-2026-11-28.md`'s scope) | Marketing |

## Counts against the baseline

| Suite | Baseline | Final | Change |
|---|---|---|---|
| Release build | 0 errors, 0 warnings | 0 errors, 0 warnings | no new warning codes |
| `dotnet format --verify-no-changes` | — | clean | |
| Unit | 1,805 | 1,876 | +71 |
| Integration | 323 | 345 | +22 |
| Frontend `tsc -b` | clean | clean | |
| Frontend lint | 0 errors / 7 warnings | 0 errors / 7 warnings | unchanged |
| Vitest | 1,441 in 137 files | 1,465 in 139 files | +24 |
| Playwright (both projects) | 162 | 172 | +10 (`ai-detection.spec.ts`: 5 tests × 2 projects) |

## Help surfaces changed

`frontend/src/features/help/helpContent.ts` (new `listener-ai-detection-score`, `creator-ai-detection`,
`admin-ai-detection`; edited `listener-ai-labels`, `creator-ai-provenance`, `admin-moderation-queue`),
`frontend/public/user-manual/index.html` (the same three sections, the same three edits, table of contents),
`frontend/src/features/help/tours/listenerTour.ts`, `creatorTour.ts`, `adminTour.ts` (one step each). Every article id
added or edited exists in both files (the manual-sync test compares them) and every tour target renders (P7).

## Known gaps

- No real SH Labs response has been captured: the adapter fixture is hand-built from the docs (marked as such).
- No integration Redis exists in this suite or CI: the Redis quota store is unit-tested against a fake `IDatabase`.
- `docker-compose.yml` does not pass `AiDetection__ShLabs__ApiKey` to the containerised API (infra out of scope).
- `AiGeneratorsAdminPage` uses the same controlled-`AlertDialog` pattern that lost focus on close here; not changed.
- The review request allows one open review per track; there is no separate 24-hour window once an admin resolves it.
- The prompt's `git grep -n "does not run AI detection"` cannot be empty repo-wide because the prompt and this report
  quote the phrase; outside `docs/` it returns nothing.

## Final self-check (§7)

| Check | Result |
|---|---|
| Release build clean, no new warning codes; `dotnet format --verify-no-changes` clean | Pass |
| Unit, integration, frontend (`tsc -b`, lint 0 errors, tests) and Playwright green; counts ≥ baseline plus new | Pass (table above) |
| No package added or removed (`git diff main -- '*.csproj' frontend/package.json frontend/pnpm-lock.yaml` empty) | Pass |
| No do-not-touch drift: nothing under §3's paths except the single `PublicTrackPage.tsx` insertion and the `ProvenanceBadge.tsx` line | Pass (also `PublicPageHeader.tsx`'s one class from P7, which §3 does not list) |
| The secret grep finds no secret value; `appsettings.json` `ApiKey` is `""` | Pass: every hit is a variable or option name, an empty value, or a test placeholder (`placeholder-for-the-test`, `sk-test-not-a-real-key-…`); gitleaks passed on every commit |
| No log line contains a presigned URL, the key or a request body | Pass: the new log lines carry counts or the fixed 401 warning; the HTTP client has every logger removed; adapter tests assert it |
| Every new endpoint has `.RequireAuthorization(...)` and a validator; the ownership 404 tests exist | Pass (`AiDetectionEndpointTests`) |
| Each new job writes exactly one Information line per run | Pass (`AiDetectionJobTests`) |
| Every new view has loading, error and empty states and works at 360 px | Pass (vitest + the P7 width passes) |
| Help updated in all three places for P5 and P6; no remaining "does not run AI detection" | Pass (outside `docs/`, see known gaps) |
| Decisions Log, Module Map, Hangfire table, specs and run report written | Pass |

## Local verify (for Phi)

1. Put a dev R2 bucket (`R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_BUCKET_NAME`, `R2_PUBLIC_URL`)
   and `SHLABS_API_KEY` in `.env` (never commit them).
2. `bash .claude/skills/run-synthcrate-app/start.sh`
3. Sign up as a creator, upload a track of 30 s or more, declare its provenance.
4. Within about a minute the creator's track page shows a result in "AI detection".
5. Publish it: the public page `/track/<slug>` shows the panel.
6. As an admin, `/platform/ai-detection` shows usage 1 of 500 and the launch banner.

```bash
git checkout feat/ai-detection
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test
corepack pnpm exec vite --port 5199 --strictPort &                      # 5173 is another app on this machine
PLAYWRIGHT_BASE_URL=http://localhost:5199 corepack pnpm exec playwright test
```
