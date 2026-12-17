# Audio cost model (risk-areas P7)

**Status:** estimates only. Finance decides budgets (decision F6). Nothing in the product pauses uploads or plays
because of cost.

Code: `Application/AudioCost/AudioCostModel.cs` (`AudioCostEstimator`, the metering and status queries),
`Infrastructure/Jobs/AudioCostBudgetJob.cs` (the daily guardrail and the `synthcrate_audio_cost_estimate_usd` gauge),
admin page `/platform/audio-cost`.

## Rates (configuration `AudioCost:Rates`)

Cloudflare R2 published pricing, verified 2026-11-24 (<https://developers.cloudflare.com/r2/pricing>):

| Key | Default | Meaning |
|---|---|---|
| `StorageUsdPerGbMonth` | 0.015 | Standard storage |
| `InfrequentAccessUsdPerGbMonth` | 0.01 | Infrequent Access storage (30-day minimum storage duration) |
| `InfrequentAccessRetrievalUsdPerGb` | 0.01 | Reading data back from Infrequent Access |
| `ClassAUsdPerMillion` | 4.50 | Writes and lists (uploads, rendition writes) |
| `ClassBUsdPerMillion` | 0.36 | Reads (every range or segment read that reaches storage) |
| `EgressUsdPerGb` | 0.00 | Free on R2; set it if another CDN or storage bills egress |
| `FreeStorageGbMonth` | 10 | Free tier, Standard storage |
| `FreeClassA` | 1,000,000 | Free tier per month |
| `FreeClassB` | 10,000,000 | Free tier per month |
| `RatesVerifiedOn`, `RatesSource` | 2026-11-24, the URL above | Shown with every estimate |

**GB are decimal** (1 GB = 1,000 MB = 10⁹ bytes).

## Scenario estimate (`AudioCostEstimator.Estimate`)

Inputs: tracks stored *T*, average original size *O* MB, rendition bitrates *k₁…kₙ* kbps, average track length *S*
seconds, monthly plays *P*, listen fraction *L*, CDN cache-hit ratio *H*, segment length *G* seconds (0 = one read
per play), share of originals in Infrequent Access *I*, new tracks per month *N*, Infrequent Access retrieval *R* GB,
transcode real-time factor *F* (an assumption).

- Rendition MB per track = Σ kᵢ × S ÷ 8 ÷ 1000; the streaming rendition is k₁.
- Originals GB = T × O ÷ 1000; renditions GB = T × (rendition MB per track) ÷ 1000.
- **Standard storage** = originals × (1 − I) + renditions; billable = max(0, that − free); cost = billable × rate.
- **Infrequent Access storage** = originals × I; cost = that × IA rate.
- **Infrequent Access retrieval** = R × retrieval rate.
- **Class A** = N × (1 original + n rendition writes); billable = max(0, A − free A); cost = billable ÷ 10⁶ × rate.
- **Class B** = P × segments per play × (1 − H); segments per play = ⌈S × L ÷ G⌉ when G > 0, else 1;
  billable = max(0, B − free B); cost = billable ÷ 10⁶ × rate.
- **Egress** = P × L × (streaming rendition MB ÷ 1000) × (1 − H) GB; cost = that × egress rate (0 on R2).
- **Transcoding minutes** = N × S ÷ 60 × n × F. **An assumption:** the real-time factor is not measured. Measure in
  staging before using it.
- **Total** = the sum of the line costs, each with its free tier subtracted.

Every estimate echoes all its inputs and the rate card it used. Egress being free does not make reads free: every
read that reaches storage is a Class B operation, so the model counts requests as well as gigabytes, and the CDN
cache-hit ratio is the main lever.

The page's Low, Medium and High presets are **illustrative inputs**, not forecasts.

## Metering from real rows

- Stored bytes = Σ `Track.OriginalBytes` + `RenditionBytes` + `PreviewBytes` over tracks that are not soft-deleted.
  Rendition bytes stay null until a full-track worker exists (F12); preview bytes are written by the preview worker
  (D60, PD140).
- Shown alongside: tracks with audio, and the top 10 creators by stored bytes.
- **Previews, on their own line (D60):** tracks with a preview, preview bytes stored, and the size of one clip,
  `AudioCost:AveragePreviewBytes` (1,920,000 = 120 s × 128 kbps).
- **Bytes served this month (estimate)** = qualified plays this month (daily aggregates, P4) ×
  `AudioCost:AveragePreviewBytes` × `AudioCost:AverageListenFraction` (placeholder 0.6, now the share of a clip heard).
  Previews are the only audio streamed today.
- **Full tracks, kept separate:** `AudioCost:AverageRenditionBytes` (placeholder 3,360,000 = 128 kbps × 3.5 min) is the
  full-track rendition assumption. Nothing full-length is served yet, so it feeds no served figure; the page shows it
  as an assumption.

## Month-to-date guardrail (`AudioCostBudgetJob`, daily 05:00)

- MTD estimate = Standard storage (stored GB above the free tier × rate × day of month ÷ days in month)
  + Class B (qualified plays × (1 − `AssumedCacheHitRatio`), above the free tier)
  + Class A (uploads started this month × (1 + `RenditionsPerTrack`), above the free tier)
  + egress (qualified plays × listen fraction × `AveragePreviewBytes` × (1 − cache-hit) × egress rate).
- The job sets the gauge `synthcrate_audio_cost_estimate_usd` (on the existing Prometheus endpoint; the replica that
  ran the job reports it), stores the result in Redis for the admin page, and logs one line.
- With `AudioCost:MonthlyBudgetUsd` set (**unset by default, F6**) and `AudioCost:AlertThresholdPercent` (80) crossed,
  admins see a banner. **It never pauses uploads or plays.**

## Infrequent Access

Infrequent Access saves $0.005 per GB-month against Standard, but adds a $0.01 per GB retrieval fee and a 30-day
minimum storage duration. A GB read back once a month costs more there than in Standard. So it suits originals that
are rarely re-read (kept for re-processing and disputes), not renditions or previews that serve plays. The model's
*I* and *R* inputs show the trade-off.

## Questions for Finance

1. The monthly audio budget (`AudioCost:MonthlyBudgetUsd`) and the alert threshold.
2. Whether originals move to Infrequent Access after a period, and the expected re-read rate.
3. Whether a CDN goes in front of storage, and its egress price and expected cache-hit ratio.
4. Which rendition set to budget for (bitrates, a preview clip, segmented delivery), once audio processing is
   designed (F12, F17).
5. Who reviews the rate card, and how often. Rates are configuration, so a price change needs no code change.
6. (D60) Preview delivery is a presigned read from the private bucket (PD141): each play is a few Class B reads (range
   requests); egress is free on R2. Spec `desktop-spec-preview-rendition-2026-12-17` §4.8 estimates about $144 a month
   at 1M tracks and 20M plays with the 120 s clip (against $129 at 60 s), at the $0.015 rate; the R2 page read on
   2026-12-17 also shows $0.0185 from 2027-01-01 (Finance to confirm the rate card).
