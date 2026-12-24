import { useState } from "react";
import { Calculator, Loader2 } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import {
  useGetAudioCostMeteringQuery,
  useLazyGetAudioCostEstimateQuery,
  type AudioCostRateCard,
  type AudioCostScenario,
} from "../audioCostApi";

/** Illustrative inputs only, not forecasts: a starting point for a scenario. */
const PRESETS: Record<"Low" | "Medium" | "High", AudioCostScenario> = {
  Low: { trackCount: 1_000, averageOriginalMb: 40, renditionKbps: "128,320", averageTrackSeconds: 210, monthlyPlays: 100_000, listenFraction: 0.6,
    cacheHitRatio: 0, segmentSeconds: 0, infrequentAccessShare: 0, newTracksPerMonth: 200, infrequentAccessRetrievalGb: 0, transcodeRealtimeFactor: 0.1 },
  Medium: { trackCount: 25_000, averageOriginalMb: 40, renditionKbps: "128,320", averageTrackSeconds: 210, monthlyPlays: 5_000_000, listenFraction: 0.6,
    cacheHitRatio: 0.5, segmentSeconds: 0, infrequentAccessShare: 0.5, newTracksPerMonth: 3_000, infrequentAccessRetrievalGb: 5, transcodeRealtimeFactor: 0.1 },
  High: { trackCount: 250_000, averageOriginalMb: 40, renditionKbps: "128,320", averageTrackSeconds: 210, monthlyPlays: 100_000_000, listenFraction: 0.6,
    cacheHitRatio: 0.9, segmentSeconds: 6, infrequentAccessShare: 0.8, newTracksPerMonth: 20_000, infrequentAccessRetrievalGb: 50, transcodeRealtimeFactor: 0.1 },
};

const FIELDS: { key: Exclude<keyof AudioCostScenario, "renditionKbps">; label: string; step: string; hint?: string }[] = [
  { key: "trackCount", label: "Tracks stored", step: "1" },
  { key: "averageOriginalMb", label: "Average original size (MB)", step: "0.1" },
  { key: "averageTrackSeconds", label: "Average track length (seconds)", step: "1" },
  { key: "monthlyPlays", label: "Plays per month", step: "1" },
  { key: "listenFraction", label: "Share of each track listened to (0 to 1)", step: "0.05" },
  { key: "cacheHitRatio", label: "CDN cache-hit ratio (0 to 1)", step: "0.05", hint: "0 means every read reaches storage." },
  { key: "segmentSeconds", label: "Segment length (seconds, 0 for one read per play)", step: "1" },
  { key: "infrequentAccessShare", label: "Share of originals in Infrequent Access (0 to 1)", step: "0.05" },
  { key: "newTracksPerMonth", label: "New tracks per month", step: "1" },
  { key: "infrequentAccessRetrievalGb", label: "GB read back from Infrequent Access per month", step: "0.1" },
  { key: "transcodeRealtimeFactor", label: "Transcode real-time factor (assumption)", step: "0.01", hint: "Not measured yet: measure in staging." },
];

const usd = (n: number) => n.toLocaleString(undefined, { style: "currency", currency: "USD", minimumFractionDigits: 2, maximumFractionDigits: 4 });
const num = (n: number) => n.toLocaleString(undefined, { maximumFractionDigits: 4 });
const gb = (bytes: number) => `${(bytes / 1_000_000_000).toLocaleString(undefined, { maximumFractionDigits: 2 })} GB`;
const mb = (bytes: number) => `${(bytes / 1_000_000).toLocaleString(undefined, { maximumFractionDigits: 2 })} MB`;

/**
 * Admin: the audio cost model (risk-areas P7.4). Every figure is an estimate from the configured rate card; Finance
 * decides. Presets are illustrative inputs.
 */
export function AudioCostPage() {
  const [scenario, setScenario] = useState<AudioCostScenario>(PRESETS.Low);
  const [estimate, { data, isFetching, error, isUninitialized }] = useLazyGetAudioCostEstimateQuery();

  function set<K extends keyof AudioCostScenario>(key: K, value: AudioCostScenario[K]) {
    setScenario((s) => ({ ...s, [key]: value }));
  }

  return (
    <div className="mx-auto max-w-4xl space-y-6 px-4 py-8">
      <header className="space-y-1">
        <h1 className="font-display text-xl font-bold tracking-tight">Audio cost model</h1>
        <p className="text-sm text-muted-foreground">
          Estimates only, from the rate card below. Finance decides budgets; nothing here changes how SynthCrate runs.
        </p>
      </header>

      <Card data-tour="admin-audio-cost-estimator">
        <CardHeader><CardTitle className="text-base">Scenario</CardTitle></CardHeader>
        <CardContent className="space-y-4">
          <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Illustrative presets">
            <span className="text-sm text-muted-foreground">Illustrative presets:</span>
            {(Object.keys(PRESETS) as (keyof typeof PRESETS)[]).map((name) => (
              <Button key={name} type="button" variant="outline" className="min-h-11" onClick={() => setScenario(PRESETS[name])}>{name}</Button>
            ))}
          </div>
          <form
            onSubmit={(e) => { e.preventDefault(); void estimate(scenario); }}
            className="grid gap-3 sm:grid-cols-2"
            noValidate
          >
            <div className="space-y-1 sm:col-span-2">
              <Label htmlFor="cost-renditions">Rendition bitrates (kbps, comma-separated)</Label>
              <Input id="cost-renditions" value={scenario.renditionKbps} onChange={(e) => set("renditionKbps", e.target.value)} />
            </div>
            {FIELDS.map((f) => (
              <div key={f.key} className="space-y-1">
                <Label htmlFor={`cost-${f.key}`}>{f.label}</Label>
                <Input
                  id={`cost-${f.key}`}
                  type="number"
                  inputMode="decimal"
                  min={0}
                  step={f.step}
                  value={scenario[f.key]}
                  onChange={(e) => set(f.key, Number(e.target.value))}
                  aria-describedby={f.hint ? `cost-${f.key}-hint` : undefined}
                />
                {f.hint && <p id={`cost-${f.key}-hint`} className="text-xs text-muted-foreground">{f.hint}</p>}
              </div>
            ))}
            <div className="sm:col-span-2">
              <Button type="submit" className="min-h-11" disabled={isFetching}>
                {isFetching && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
                Estimate
              </Button>
            </div>
          </form>
        </CardContent>
      </Card>

      <section aria-labelledby="cost-result-heading" aria-live="polite" className="space-y-3">
        <h2 id="cost-result-heading" className="text-base font-semibold">Monthly estimate</h2>
        {isUninitialized && (
          <ResourceEmptyState icon={<Calculator className="h-10 w-10" />} heading="No estimate yet" body="Choose a preset or enter your numbers, then choose Estimate." />
        )}
        {isFetching && <p className="text-sm text-muted-foreground" role="status">Estimating…</p>}
        {error && !isFetching && (
          <p className="text-sm text-destructive-text" role="alert">The estimate could not be calculated. Check the numbers and try again.</p>
        )}
        {data && !isFetching && (
          <div className="space-y-3">
            <div className="overflow-x-auto">
            <table className="w-full min-w-[32rem] text-left text-sm">
              <caption className="sr-only">Estimated monthly cost by item</caption>
              <thead>
                <tr className="border-b">
                  <th scope="col" className="py-2 font-medium">Item</th>
                  <th scope="col" className="py-2 text-right font-medium">Quantity</th>
                  <th scope="col" className="py-2 text-right font-medium">Billable</th>
                  <th scope="col" className="py-2 text-right font-medium">Estimate (USD)</th>
                </tr>
              </thead>
              <tbody className="divide-y">
                {data.lines.map((l) => (
                  <tr key={l.item}>
                    <th scope="row" className="py-2 font-normal">
                      {l.item}
                      <span className="block text-xs text-muted-foreground">{l.formula}</span>
                    </th>
                    <td className="py-2 text-right tabular-nums">{num(l.quantity)} {l.unit}</td>
                    <td className="py-2 text-right tabular-nums">{num(l.billableQuantity)}</td>
                    <td className="py-2 text-right tabular-nums">{usd(l.costUsd)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr className="border-t font-semibold">
                  <th scope="row" className="py-2">Total estimate per month</th>
                  <td colSpan={3} className="py-2 text-right tabular-nums">{usd(data.totalUsd)}</td>
                </tr>
              </tfoot>
            </table>
            </div>
            <p className="text-sm">Transcoding: about {num(data.transcodingMinutes)} minutes per month. {data.transcodingNote}</p>
            <RateCard rates={data.rates} />
          </div>
        )}
      </section>

      <MeteringCard />
    </div>
  );
}

function RateCard({ rates }: { rates: AudioCostRateCard }) {
  return (
    <details className="rounded-md border p-3 text-sm">
      <summary className="cursor-pointer font-medium">Rate card (verified {rates.ratesVerifiedOn})</summary>
      <dl className="mt-2 grid gap-1 sm:grid-cols-2">
        {Object.entries(rates).filter(([k]) => k !== "ratesVerifiedOn" && k !== "ratesSource").map(([k, v]) => (
          <div key={k} className="flex justify-between gap-2"><dt className="text-muted-foreground">{k}</dt><dd className="tabular-nums">{String(v)}</dd></div>
        ))}
      </dl>
      <p className="mt-2 text-xs text-muted-foreground">Source: {rates.ratesSource}</p>
    </details>
  );
}

function MeteringCard() {
  const { data, isLoading, isError, refetch } = useGetAudioCostMeteringQuery();
  return (
    <Card>
      <CardHeader><CardTitle className="text-base">What is stored now</CardTitle></CardHeader>
      <CardContent className="space-y-3 text-sm">
        {isLoading && <p className="text-muted-foreground" role="status">Loading storage figures…</p>}
        {isError && (
          <div role="alert" className="space-y-2">
            <p className="text-destructive-text">Storage figures could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && (
          <>
            <p>
              {gb(data.totalStoredBytes)} of audio across {data.tracksWithAudio.toLocaleString()} tracks
              (originals {gb(data.originalBytes)}, renditions {gb(data.renditionBytes)}, previews {gb(data.previewBytes)}).
            </p>
            {data.tracksWithPreview !== undefined && data.averagePreviewBytes !== undefined && (
              <p>
                Previews: {data.tracksWithPreview.toLocaleString()} tracks have one, {gb(data.previewBytes)} stored, about{" "}
                {mb(data.averagePreviewBytes)} each (2 minutes at 128 kbps).
              </p>
            )}
            <p>
              This month: {data.qualifiedPlaysThisMonth.toLocaleString()} plays, about {gb(data.estimatedBytesServedThisMonth)} of previews served
              <span className="text-muted-foreground"> ({data.servedNote})</span>
            </p>
            {data.averageFullTrackBytes !== undefined && (
              <p className="text-muted-foreground">
                Full tracks: none are streamed yet. The model assumes {mb(data.averageFullTrackBytes)} per full-track rendition when they are.
              </p>
            )}
            {data.topCreators.length === 0 ? (
              <p className="text-muted-foreground">No audio stored yet.</p>
            ) : (
              <table className="w-full text-left">
                <caption className="sr-only">Creators using the most storage</caption>
                <thead><tr className="border-b"><th scope="col" className="py-1 font-medium">Creator</th><th scope="col" className="py-1 text-right font-medium">Tracks</th><th scope="col" className="py-1 text-right font-medium">Stored</th></tr></thead>
                <tbody className="divide-y">
                  {data.topCreators.map((c) => (
                    <tr key={c.artistId}><td className="py-1">{c.creatorName}</td><td className="py-1 text-right tabular-nums">{c.tracks}</td><td className="py-1 text-right tabular-nums">{gb(c.storedBytes)}</td></tr>
                  ))}
                </tbody>
              </table>
            )}
          </>
        )}
      </CardContent>
    </Card>
  );
}
