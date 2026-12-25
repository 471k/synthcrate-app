import { Skeleton } from "@/shared/components/ui/skeleton";
import { cn } from "@/shared/utils/cn";
import { ALL_TRACK_COLUMNS, COLUMN_CLASS, type TrackColumn, type TrackListVariant } from "./trackListContext";

/**
 * Loading rows at the final row height (D24 DP11, ui-reference §3 States), so the list doesn't shift when the tracks
 * arrive. The wrapper is the status ("Loading tracks"); the grey blocks are hidden from assistive technology.
 * D58: the text column is the title line (24 px), the creator line (16 px) and the five-lines strip (4 + 35 px) where a
 * row draws it under the creator; a `table` list with the "parts" column reserves the strip in that column from page-lg.
 * D64: a `plate` row is 64 px: the 48 px cover, no strip, and the channel from page-md. `listClassName` lays the rows out
 * as the list will be (the home page's two columns).
 */
export function TrackRowSkeleton({ rows, variant = "table", columns = ALL_TRACK_COLUMNS, leading = false, showCover = true, label = "Loading tracks",
  listClassName }: {
  rows: number;
  variant?: TrackListVariant;
  columns?: readonly TrackColumn[];
  /** Reserve the rank column; "place" also holds a chart's movement: under the rank, and beside it from page-md (D69). */
  leading?: boolean | "place";
  showCover?: boolean;
  label?: string;
  listClassName?: string;
}) {
  const plate = variant === "plate";
  return (
    <div role="status" aria-label={label} data-testid="track-row-skeleton">
      <span className="sr-only">{label}…</span>
      <div aria-hidden="true" className={cn("divide-y divide-rule", listClassName)}>
        {Array.from({ length: rows }, (_, i) => (
          <div key={i} data-testid="track-row-skeleton-row"
            className={cn("flex items-center py-1.5", plate ? "min-h-16 gap-2 px-1 page-md:gap-3 page-md:px-2" : "min-h-14 gap-3 px-3")}>
            {leading && <Skeleton className={cn("h-4 shrink-0", plate ? "w-6 page-md:w-7" : leading === "place" ? "w-10 page-md:w-21" : "w-8")} />}
            {showCover && <Skeleton className={cn("shrink-0", plate ? "h-12 w-12" : "h-10 w-10")} />}
            {/* The provenance button's footprint (44 px less its negative margins). */}
            {!plate && <Skeleton className="h-4 w-4 shrink-0 mx-1.5" />}
            <div className="min-w-0 flex-1">
              <div className="flex h-6 items-center"><Skeleton className={cn("h-4", i % 2 === 0 ? "w-2/3" : "w-1/2")} /></div>
              <div className="flex h-4 items-center"><Skeleton className="h-3 w-1/3" /></div>
              {!plate && (
                <Skeleton data-testid="track-row-skeleton-strip"
                  className={cn("mt-1 h-[35px] w-full max-w-80", variant === "table" && columns.includes("parts") && "page-lg:hidden")} />
              )}
            </div>
            {variant === "table" && (
              <div className="hidden items-center gap-3 page-lg:flex">
                {columns.map((c) => <Skeleton key={c} className={cn("shrink-0", c === "parts" ? "h-10" : "h-3", COLUMN_CLASS[c])} />)}
              </div>
            )}
            {plate && <Skeleton className="hidden h-[46px] w-[132px] shrink-0 page-md:block" />}
            {plate && <Skeleton className="h-11 w-11 shrink-0 rounded-full" />}
            {/* The actions button's 44 px box, so a loading row is exactly as tall as a real one. */}
            <div className="flex h-11 w-11 shrink-0 items-center justify-center"><Skeleton className="h-5 w-5" /></div>
          </div>
        ))}
      </div>
    </div>
  );
}
