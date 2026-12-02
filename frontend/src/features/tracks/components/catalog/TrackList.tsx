import type { ReactNode } from "react";
import { cn } from "@/shared/utils/cn";
import {
  ALL_TRACK_COLUMNS,
  COLUMN_CLASS,
  COLUMN_LABEL,
  TrackListContext,
  type TrackColumn,
  type TrackListVariant,
} from "./trackListContext";

/**
 * The one list of catalog tracks (D24 DP5, ui-reference §3): Discover, charts, genre, creator, release and home pages.
 * No outer border or box, only hairlines between rows. A `table` list adds a visual header row (Title, then its
 * columns) from `page-lg`, on the same column widths as its rows. Its labels are `aria-hidden` because every cell names
 * itself for screen readers. `headerStart` replaces "Title" as the first cell (D26 DP13: Discover's result count) and,
 * unlike the labels, is read out. `ordered` renders an `<ol>` (chart ranks, a release's track order).
 */
export function TrackList({ label, variant, columns = ALL_TRACK_COLUMNS, ordered = false, headerStart, className, listClassName, children }: {
  label: string;
  variant: TrackListVariant;
  /** The `table` columns this page's data has (default: genre, released, length). */
  columns?: readonly TrackColumn[];
  ordered?: boolean;
  /** Content for the header row's first cell in place of "Title" (shown only where the header is, from page-lg). */
  headerStart?: ReactNode;
  className?: string;
  listClassName?: string;
  children: ReactNode;
}) {
  const List = ordered ? "ol" : "ul";
  return (
    <TrackListContext.Provider value={{ variant, columns }}>
      <div className={className}>
        {variant === "table" && (
          <div data-testid="track-list-header"
            className="hidden items-center gap-3 border-b border-rule px-3 pb-2 text-xs font-medium text-muted-foreground page-lg:flex">
            {headerStart !== undefined
              ? <div className="min-w-0 flex-1">{headerStart}</div>
              : <span aria-hidden="true" className="flex-1">Title</span>}
            {columns.map((c) => <span key={c} aria-hidden="true" className={cn("shrink-0", COLUMN_CLASS[c])}>{COLUMN_LABEL[c]}</span>)}
            <span aria-hidden="true" className="w-11 shrink-0" />
          </div>
        )}
        <List aria-label={label} className={cn("divide-y divide-rule", listClassName)}>{children}</List>
      </div>
    </TrackListContext.Provider>
  );
}
