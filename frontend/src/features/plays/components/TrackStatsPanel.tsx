import { BarChart3 } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { useGetTrackStatsQuery } from "../playsApi";
import type { TrackStats } from "../plays.types";

type CountKey = "filteredAsAutomated" | "duplicates" | "ownPlays" | "belowThreshold" | "whileNotVisible";

const FILTERED: { key: CountKey; label: string; hint: string }[] = [
  { key: "filteredAsAutomated", label: "Filtered as automated", hint: "Bots, scripted players and unusually fast repeat traffic." },
  { key: "duplicates", label: "Repeats", hint: "The same listener replaying within a short time, or past the daily limit." },
  { key: "ownPlays", label: "Your own plays", hint: "Plays from your own account never count." },
  { key: "belowThreshold", label: "Too short", hint: "Stopped before the minimum listening time." },
  { key: "whileNotVisible", label: "While unavailable", hint: "Played while the track was not public." },
];

function count(stats: TrackStats, key: CountKey): string {
  return stats[key].toLocaleString();
}

/**
 * A creator's play counts for one track (risk-areas P4.7). Excluded plays are shown in broad categories only; the
 * exact rules stay private so they can't be gamed. Figures come from the hourly aggregation.
 */
export function TrackStatsPanel({ trackId }: { trackId: string }) {
  const { data, isLoading, isError, refetch } = useGetTrackStatsQuery(trackId);

  return (
    <section aria-labelledby="track-stats-heading" className="space-y-3" data-tour="creator-track-stats">
      <h2 id="track-stats-heading" className="flex items-center gap-2 text-base font-semibold">
        <BarChart3 className="h-4 w-4" aria-hidden="true" /> Plays
      </h2>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading plays…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">Play counts could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && (
        <>
          <dl className="grid grid-cols-2 gap-3">
            <div className="rounded-md border p-3">
              <dt className="text-xs text-muted-foreground">Plays</dt>
              <dd className="text-2xl font-semibold tabular-nums">{data.qualifiedPlays.toLocaleString()}</dd>
            </div>
            <div className="rounded-md border p-3">
              <dt className="text-xs text-muted-foreground">Counting toward charts</dt>
              <dd className="text-2xl font-semibold tabular-nums">{data.chartEligiblePlays.toLocaleString()}</dd>
            </div>
          </dl>
          {data.notCountedTowardCharts > 0 && (
            <p className="text-xs text-muted-foreground">
              {data.notCountedTowardCharts.toLocaleString()} of your plays came from visitors who weren&apos;t signed in or
              from embedded players. They count as plays but not toward charts for now.
            </p>
          )}
          <div className="space-y-1">
            <h3 className="text-sm font-medium">Not counted</h3>
            <ul className="divide-y text-sm">
              {FILTERED.map(({ key, label, hint }) => (
                <li key={key} className="flex items-start justify-between gap-3 py-1.5">
                  <span>
                    {label}
                    <span className="block text-xs text-muted-foreground">{hint}</span>
                  </span>
                  <span className="tabular-nums">{count(data, key)}</span>
                </li>
              ))}
            </ul>
          </div>
          <p className="text-xs text-muted-foreground">
            {data.lastDay ? `Updated hourly. Counted since ${data.firstDay ?? data.lastDay}.` : "No plays yet. Counts update hourly."}
          </p>
        </>
      )}
    </section>
  );
}
