import { Skeleton } from "@/shared/components/ui/skeleton";
import { cn } from "@/shared/utils/cn";
import { ALL_TRACK_COLUMNS, COLUMN_CLASS, type TrackColumn, type TrackListVariant } from "./trackListContext";

/**
 * Loading rows at the final row height (D24 DP11, ui-reference §3 States), so the list doesn't shift when the tracks
 * arrive. The wrapper is the status ("Loading tracks"); the grey blocks are hidden from assistive technology.
 * D58: the text column is the title line (24 px), the creator line (16 px) and the five-lines strip (4 + 35 px) where a
 * row draws it under the creator; a `table` list with the "parts" column reserves the strip in that column from page-lg.
 */
export function TrackRowSkeleton({ rows, variant = "table", columns = ALL_TRACK_COLUMNS, leading = false, showCover = true, label = "Loading tracks" }: {
  rows: number;
  variant?: TrackListVariant;
  columns?: readonly TrackColumn[];
  /** Reserve the rank column of a chart. */
  leading?: boolean;
  showCover?: boolean;
  label?: string;
}) {
  return (
    <div role="status" aria-label={label} data-testid="track-row-skeleton">
      <span className="sr-only">{label}…</span>
      <div aria-hidden="true" className="divide-y divide-rule">
        {Array.from({ length: rows }, (_, i) => (
          <div key={i} data-testid="track-row-skeleton-row" className="flex min-h-14 items-center gap-3 px-3 py-1.5">
            {leading && <Skeleton className="h-4 w-8 shrink-0" />}
            {showCover && <Skeleton className="h-10 w-10 shrink-0" />}
            {/* The provenance button's footprint (44 px less its negative margins). */}
            <Skeleton className="h-4 w-4 shrink-0 mx-1.5" />
            <div className="min-w-0 flex-1">
              <div className="flex h-6 items-center"><Skeleton className={cn("h-4", i % 2 === 0 ? "w-2/3" : "w-1/2")} /></div>
              <div className="flex h-4 items-center"><Skeleton className="h-3 w-1/3" /></div>
              <Skeleton data-testid="track-row-skeleton-strip"
                className={cn("mt-1 h-[35px] w-full", variant === "table" && columns.includes("parts") && "page-lg:hidden")} />
            </div>
            {variant === "table" && (
              <div className="hidden items-center gap-3 page-lg:flex">
                {columns.map((c) => <Skeleton key={c} className={cn("shrink-0", c === "parts" ? "h-10" : "h-3", COLUMN_CLASS[c])} />)}
              </div>
            )}
            {/* The actions button's 44 px box, so a loading row is exactly as tall as a real one. */}
            <div className="flex h-11 w-11 shrink-0 items-center justify-center"><Skeleton className="h-5 w-5" /></div>
          </div>
        ))}
      </div>
    </div>
  );
}
