import { Button } from "@/shared/components/ui/button";
import { useGetMyUploadQuotaQuery } from "../tracksApi";
import type { CreatorQuota, CreatorQuotaItem } from "../tracks.types";

function formatValue(item: CreatorQuotaItem, value: number): string {
  if (item.key !== "storage_bytes_total") return String(value);
  return value >= 1024 ** 3 ? `${(value / 1024 ** 3).toFixed(1)} GB` : `${(value / 1024 ** 2).toFixed(1)} MB`;
}

const PHRASES: Record<CreatorQuotaItem["key"], string> = {
  uploads_per_day: "uploads today",
  tracks_total: "tracks",
  storage_bytes_total: "storage",
  pending_uploads: "uploads being processed",
};

/** One line per limit: "3 of 5 uploads today". */
export function QuotaList({ quota }: { quota: CreatorQuota }) {
  return (
    <ul className="space-y-1 text-sm">
      {quota.items.map((item) => (
        <li key={item.key}>
          {formatValue(item, item.used)} of {formatValue(item, item.limit)} {PHRASES[item.key]}
          {item.overridden && <span className="text-xs text-muted-foreground"> (set by an admin)</span>}
        </li>
      ))}
    </ul>
  );
}

/** The creator's own upload limits, with loading, error and empty states (risk-areas P3.5). */
export function UploadQuotaSummary() {
  const { data, isLoading, isError, refetch } = useGetMyUploadQuotaQuery();
  return (
    <div className="space-y-1 rounded-md border p-3" aria-labelledby="quota-heading">
      <h3 id="quota-heading" className="text-sm font-medium">Your upload limits</h3>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading your limits…</p>}
      {isError && (
        <div role="alert" className="flex items-center gap-2 text-sm">
          <span className="text-destructive-text">Your limits could not be loaded.</span>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.items.length === 0 && <p className="text-sm text-muted-foreground">No limits apply.</p>}
      {data && data.items.length > 0 && <QuotaList quota={data} />}
    </div>
  );
}
