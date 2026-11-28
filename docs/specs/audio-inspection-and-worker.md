# Audio inspection and processing worker (F12, F17)

**Owner:** Phi (F12), Product (F17) · **Status:** ports only (risk-areas P1–P3, 2026-11-28)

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
- **Metering fields:** `Track.RenditionBytes` and `PreviewBytes` exist, null until a worker writes them (P7).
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
