# Run report: preview rendition, row play and the persistent player, switched on (D60)

Prompt: `claude-shared\handoffs\desktop-prompt-preview-player-2026-12-17.md`; design authority
`claude-shared\handoffs\desktop-spec-preview-rendition-2026-12-17.md`. Run by Claude Code on 2026-12-17 (Europe/Paris),
fully autonomous, on `feat/preview-player` from `main` = `ed5465f`. Decisions: PD140–PD145 (Phi) recorded; Code's own
PD146–PD153. No STOP. **Merge (PD144, PD145):** the branch is pushed, one PR is opened and merged with a merge commit
only if every section 8 gate holds; the outcome (merge commit, or the first failed gate) is in
`claude-shared\handoffs\code-instructions-desktop-2026-12-17c.md`, since this report precedes the merge.

## 1. What was built

| Phase | Change | Commit |
|---|---|---|
| P1 | `Track` preview fields (`PreviewObjectKey`, `PreviewStartMs`, `PreviewDurationMs`, `PreviewBitrateKbps`, `PreviewRenderedAt`, `PreviewBytes`) with `AttachPreview`, `DropPreview`, `HasPreview`; migration `AddTrackPreview`. `PreviewOptions` (validated at start), `PreviewWindow` (120 s from the middle; whole track at 135 s or less). `FfmpegPreviewRenderer` (ffprobe duration, AAC 128 kbps `.m4a` under `audio/preview/{trackId:N}/{uuid}.m4a`, timeout, argument list with no shell). Jobs: `PreviewRenderJob` after `HashOriginalJob`, `PreviewSyncJob` on takedown, hide, delete and restore (`CatalogChangeEffects`), `PreviewOrphanCleanupJob` daily 04:40; the catalog purge and the reference reader cover preview keys. Cost model: `AveragePreviewBytes` 1,920,000 with its own line on `/platform/audio-cost`. API image installs `ffmpeg` | `d7967bd` |
| P2 | `GET /api/v1/tracks/{slug}/preview` (anonymous, `preview` rate limit 120 a minute per hashed /24 or /48 prefix) and `GET /api/v1/creator/tracks/{id}/preview` (`CreatorAndAbove`, `CatalogOwnershipGuard`): a 5-minute presigned read of the preview key only, `Cache-Control: no-store`, never logged. `Preview:Enabled` false answers 404 `PREVIEWS_OFF`. CSP `media-src` gains `${CSP_MEDIA_ORIGINS}` (compose and the CSP harness set the R2 host) | `858e15f` |
| P3 | Rows, the release page, the public track and the creator's track carry `HasPreview`. `features/player`: one slice (`playerSlice`), `previewApi`, `PlayerHost` (one `<audio>` element in the router root, Media Session, the one approved effect), `PlayerBar` (fixed bottom bar: cover, title, creator, provenance, previous, play/pause, next, seek, volume, close; two rows under 768 px), `PlayButton` on every track row (over the cover), on the track page and on the creator's audition card. An expired link is asked for again once; a failure shows "Couldn't load this preview." with Try again. Never autoplays. Help article `listener-preview-player`, a creator upload tip, the manual and a listener tour step | `bebc370` |
| P4 | `startPlay` and `completePlay` in `playsApi`; `listening.ts` measures time actually played; one start per play session (source Web), one complete at the live `MinListenSeconds`; 404, 503 and 429 ignored; auditions never count. The preview link carries `MinListenMs`. The play load test asks for the preview link first when `TRACK_SLUG` is set. Help sentence on counting | `cef0628` |
| Fix | Audio cost metering card tolerates an API without the preview fields (§4 item 6) | `9503b7c` |
| Records | Decisions Log PD140–PD153, module map row, AllowAnonymous row (P2), three approved `IgnoreQueryFilters()` rows (count 52 → 55), `backend.md`, `frontend.md`, `database.md`, `conventions.md`, `docs/specs/audio-inspection-and-worker.md`, `docs/specs/audio-cost-model.md`, `docs/infra/content-security-policy.md`, this report | `8aa4d79` and the records commit |

**MinListenSeconds exposure (P4 asks to report which):** the preview response's `MinListenMs` is
`IOptions<PlayOptions>.Value.MinListenSeconds * 1000`, read per request in both preview handlers. The client holds no
copy: `listening.shouldComplete` compares against the value that came with the link.

**Not changed (do-not-touch, diffed against `ed5465f`):** `PlayOptions.cs`, `ChartOptions`, `PlayCommands`, the play
token format, `IAudioStorage.cs`, `.github/workflows`, `k8s/`, `docker/`, every `.env*`, `AccountActionLink*`,
`docs/infra/cd.yml.inherited`, the dormant modules. `git diff --stat ed5465f` over those paths is empty.
`Plays:IngestionEnabled`, `CountAnonymousPlays` and `CountEmbedPlays` stay false (code defaults, no appsettings entry).
**No new npm or NuGet package** (a native range input instead of a Radix slider). **ffmpeg is a system binary** (Debian
`ffmpeg` in `SynthCrate.API/Dockerfile`; LGPL/GPL build from Debian, adds about 415 MB to the image, see §6).

## 2. Help

`listener-preview-player` (new, every role, `/discover`): play from any row, the bar, keyboard and lock-screen controls,
previews are 2 minutes from the middle (or the whole short track), and plays count after about 30 seconds and may not
show in charts yet. `creator-upload-track`: the preview is made after upload, its length, and it stops within minutes
when a track is taken down. `public/user-manual/index.html`: the same section, tips and links. Listener tour: one step
on the first row's play button after Charts.

## 3. Tests

| Suite | Baseline (`ed5465f`) | This branch |
|---|---|---|
| Unit | 2425 | **2499** |
| Integration | 673 | **706** |
| Vitest | 1985 | **2020** (182 files: the full run gave 2019, plus the metering test added with the fix) |
| Playwright (light and dark) | 364 | **378**: the full run gave 376 passed and 2 failed (the same axe test in both schemes, see §4 item 6); after `9503b7c` that spec passes 14/14 |
| test:csp | 16 | **18** |
| Entry bundle (gzip, budget 325 KB) | 300.0 KB | **303.5 KB** |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings (unchanged); `tsc -b` clean; raw palette ok |

New tests by phase:

- **P1:** `PreviewTests` (unit: window maths at 135/136 s and edges, options validation, renderer arguments with no
  shell, attach/drop rules); `PreviewJobTests` (integration: render after hash, sync on takedown/hide/delete/restore,
  orphan cleanup, purge, reference reader; `[FfmpegFact]` renders a real file when ffmpeg is installed).
- **P2:** `PreviewEndpointTests` (5-minute read of the preview key and never the original; 404 for hidden, taken down,
  unpublished, release unpublished, deleted and suspended; no preview 404; kill switch 404 `PREVIEWS_OFF` on both
  routes; malformed slug 422; the link never in logs; anonymous route with the `preview` limiter; creator route:
  another creator 404, anonymous 401, listener 403, owner and admin 200; `IAudioStorage` has no "Public" member),
  `PreviewRateLimitingTests` (429 past 120), `PreviewPartitionKeyTests` (prefix bucketing, no address in the key).
- **P3:** `PublicTrackRowPayloadTests` row flag; Vitest `playerSlice` (11) and `Player` (10); Help and tour tests;
  Playwright `preview-player.spec.ts` (no autoplay, the element survives navigation, keyboard, one row at 1280 and two
  at 390 with no overflow, axe, reduced motion, creator audition) in both colour schemes; test:csp (a preview plays
  from the R2 host; another host refused by `media-src`).
- **P4:** Vitest `listening` (5) and `Player` counting (7: one start per session, pause keeps one token, one complete at
  30 s measured, scrubbing adds nothing, 503/429/404 from start silent, 429 from complete silent, next track starts a
  new session); integration `PreviewPlayCountingTests` (ingestion on in the test host: the player's exact requests write
  one `PlayEvent` with source Web and 64-hex hashes only; a second complete with the same client event id writes
  nothing; the link carries the live `MinListenSeconds`).

## 4. Deviations

1. **Decision numbers start at PD146, not PD144:** PD144 and PD145 are Phi's (the GitHub go-ahead and the merge rule).
2. **`PlayerHost` is in the router root (`ScrollRestorationRoot`), not `AppRoot` (PD151):** the public catalog routes
   are siblings of `AppRoot`, so a player there would vanish between `/charts` and `/discover`.
3. **The slice keeps the current track as `queue[index]`** rather than top-level `trackId`/`slug` fields; selectors give
   the same reads.
4. **`AttachPreview` is allowed on Published tracks (PD146)** so a restore or re-sync renders again without a status change.
5. **`MinListenSeconds` reaches the client through the preview response (PD152)**, not a new config endpoint.
6. **Fix found by the full Playwright run (`9503b7c`):** P1's preview fields on the audio cost metering card crashed the
   card when the API (or the risk-areas axe test's mock) did not send them. The three fields are now optional, the card
   skips their lines when absent (the frontend and API deploy separately), the mock sends them, and the test waits for
   the card before its scan, so a crash there fails it every time rather than by timing.

## 5. Open decisions (never guessed)

- **Budget (F6) and the kill switch default** once Finance answers (Finance).
- **Uploader terms for a 120 s clip** (Legal).
- **`Plays:IngestionEnabled`** stays off: previews play but do not count until the staging load test
  (`load-tests/play-ingestion.js`, now with a preview case) runs and Phi turns it on.
- **Where the worker runs in production** (today `Preview:Worker:Mode` defaults to `InProcess`: Hangfire in the API
  process, which is why the API image carries ffmpeg).
- **R2 storage rate:** the cost model uses $0.015 per GB-month; the R2 pricing page read on 2026-12-17 also shows
  $0.0185 from 2027-01-01 (`docs/specs/audio-cost-model.md`). Finance to confirm the rate card.

## 6. Known gaps

- **CI has no ffmpeg:** the `[FfmpegFact]` test is skipped there; it ran locally.
- **`CSP_MEDIA_ORIGINS` is not set in `k8s/base/frontend-deployment.yaml`** (k8s is do-not-touch): a k8s frontend would
  refuse preview audio until it is set to the R2 host (`docs/infra/content-security-policy.md`).
- **API image size:** 982 MB with ffmpeg (`docker history`: the apt layer with `curl` and `ffmpeg` is 428 MB, so
  ffmpeg adds about 415 MB over a curl-only image of roughly 570 MB); Debian's `ffmpeg` pulls the full codec set. A static ffmpeg or a separate
  worker image would shrink the API image.
- **iOS Safari's user-gesture audio unlock** is not verified on a device (Playwright runs Chromium only).
- **Row flags are cached:** with the switch turned off, rows still show play buttons until their data refreshes; the
  first click answers `PREVIEWS_OFF`, which hides every control for the session.
- **Release page rows gain a 44 px play column**, so on a 360 px screen the generator tag may hide sooner.

## 7. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~Preview"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~Preview"   # Docker
cd frontend && pnpm exec vitest run src/features/player src/features/help
pnpm exec playwright test e2e/preview-player.spec.ts
pnpm test:csp   # Docker
```

To hear a real preview: `docker compose up`, upload a track as a creator (the worker renders the clip after the hash
job), publish it, then press play on its row; `Preview__Enabled=false` turns every play control off.
