# Audio inspection and processing worker (F12, F17)

**Owner:** Phi (F12), Product (F17) · **Status:** ports only (risk-areas P1–P3, 2026-11-28); **the preview clip is built
(D60, 2026-12-17, PD140–PD143): see "Preview worker" below.** Inspection proper, renditions and analysis stay open (F12).

## Question
How are uploaded originals inspected (duration, bitrate, sample rate, loudness) and turned into renditions, previews,
waveforms and BPM/key, and where does that code run?

## What exists
- **Upload flow (D11c):** staging, then sniffing the first bytes (WAV, FLAC, AIFF, MP3 magic numbers), then copying
  to `audio/original/{trackId}/{uuid}.{ext}`; size from storage HEAD; SHA-256 hashing (`HashOriginalJob`).
- **Ports:**
  - `IAudioInspector`: `NotConfiguredAudioInspector` returns "unavailable", so `Track.InspectionPending = true`;
  - `IAudioProcessingGateway`: a development gateway marks tracks processed, on an allow-list for Development and
    Testing only.
- **Metering fields:** `Track.RenditionBytes` exists, null until a full-track worker writes it (P7); `PreviewBytes` is
  written by the preview worker (D60).
- **Not enforced:** `Upload:MaxDurationSeconds` (900, a placeholder) and any bitrate minimum. F17 asks whether a
  320 kbps MP3 minimum fits what AI generators export. That is unchecked, because enforcing it needs inspection.

## Options
| Shape | Pros | Cons |
|---|---|---|
| Worker container (ffmpeg + analysis tools) pulling jobs from a queue | Isolates native code and CPU; scales separately; crashes don't hit the API | New deployable and queue contract |
| In-process in the API via Hangfire | No new service | ffmpeg on API pods; CPU spikes on request-serving pods; harder resource limits |
| Managed transcoding (cloud media services) | No ffmpeg to run | Per-minute cost; audio leaves the bucket provider; vendor lock |

## Pipeline to decide
1. **Inspect:** container and codec, duration, bitrate, sample rate, channels, true-peak and integrated loudness;
   reject beyond caps (F5, F17).
2. **Renditions:** streaming format (AAC or Opus at what bitrates; HLS segments or progressive) and a preview clip;
   write sizes back for metering.
3. **Analysis:** waveform peaks; optional BPM and key (open-source vs vendor); fingerprint (F9).
4. **Report back:** `Processed` or `Failed` with a plain reason (state machine from P1).

## Recommendation
A worker container with ffmpeg, consuming a job per track from the existing Hangfire pipeline (or a queue), behind the
existing ports, so the API changes only in the gateway implementation. Measure the transcode real-time factor in
staging; it feeds the P7 cost model. Decide F17 with real exports from each generator before enforcing any bitrate
floor.

## Preview worker (D60, 2026-12-17; PD140 to PD143, PD146 to PD148)

Built in the API process as a Hangfire job, behind the existing ports, as a first step toward the recommendation above.
The dedicated worker container remains the target for production (open item: no production exists).

- **Selection:** `Preview:Worker:Mode` (`Off` | `InProcess`; unset means `InProcess` while `Preview:Enabled`, which is
  true by default, PD143). `InProcess` registers `PreviewAudioProcessingGateway` for `IAudioProcessingGateway`; `Off`
  keeps the gateway the environment had (Dev on the Development/Testing allow-list, NotConfigured elsewhere). That
  gateway is also `AudioProcessingFallback`.
- **Flow:** `HashOriginalJob` → `SubmitAsync` → `PreviewRenderJob`. No ffmpeg, no audio storage, or the worker off: one
  Warning per process and the track goes to the fallback gateway (so a missing worker never breaks upload or publish).
  Otherwise `Uploaded` → `Processing`; the original is copied to a temp file through `IAudioStorage.OpenReadAsync`;
  ffprobe measures the duration when none is known (stored in `Track.DurationMs`; `InspectionPending` and the caps stay
  F12); the window is `PreviewWindow.For`; ffmpeg renders; the file is uploaded through the bucket's existing presigned
  PUT (`IAudioStorage` is unchanged, PD4) to `audio/preview/{trackId}/{uuid}.m4a`, its size read back with a HEAD;
  `Track.AttachPreview`; `Processed`.
- **Window (PD140):** a track of `Preview:ShortTrackFullSeconds` (135) or less plays whole; otherwise
  `start = clamp((duration − clip) / 2, 0, duration − clip)` with `Preview:ClipSeconds` 120. Beatport's default preview is
  the middle two minutes, picked automatically; this matches it.
- **Encoding (verified with ffmpeg 9.0 locally and the image's 6.1.1):** `-ss {start} -t {clip} -i {input} -vn
  -map_metadata -1 -ac 2 -ar 44100 -c:a aac -b:a 128k -af "afade=t=in:d=0.15,afade=t=out:st={clip−0.15}:d=0.15"
  -movflags +faststart`, as an argument list (no shell). AAC-LC in MP4 with the index first, so `<audio>` starts on a
  range read. A 120 s clip is about 1.92 MB. `-map_metadata -1` keeps the original's tags out of a public clip.
- **Limits:** each ffmpeg or ffprobe run is stopped after `Preview:Worker:TimeoutSeconds` (300); up to
  `Preview:Worker:MaxAttempts` (3) attempts; then a track being processed fails with a plain reason; a published track
  getting its preview again keeps its status. A file whose duration can't be read fails at once.
- **Takedown, hide, delete (PD147):** `CatalogChangeEffects` enqueues `PreviewSyncJob`, which deletes the preview object
  of a hidden, taken-down or deleted track (or release) and clears the fields; a restore enqueues a new render. The
  public endpoint answers 404 at once through the visibility rule; URLs already issued live out their 5-minute TTL.
- **Clean-up:** `DeletedCatalogPurgeJob` deletes the preview with the original; `PreviewOrphanCleanupJob` (daily 04:40)
  deletes `audio/preview/` objects older than 24 hours that no row points at. The public bucket's
  `OrphanedObjectSweepJob` counts `Track.PreviewObjectKey` as a reference (source 15) for the Development/Testing case
  where audio shares the public bucket.
- **Where ffmpeg runs:** the API image installs `ffmpeg` (one line in `SynthCrate.API/Dockerfile`; Ubuntu's 6.1.1 with
  ffprobe). CI has no ffmpeg: the real-ffmpeg integration test reports itself skipped there.
- **Not built:** inspection caps (`Upload:MaxDurationSeconds`), full-track renditions, waveform peaks, BPM and key
  (PD87), a creator-chosen preview start (P5), a separate worker deployment.
