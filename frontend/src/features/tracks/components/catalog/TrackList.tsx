import { useMemo, type ReactNode } from "react";
import { toQueue, type PlayableSource } from "@/features/player/queue";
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
 * itself for screen readers. They are plain labels, not sort buttons (PD157): normal weight, the default cursor, no hover
 * style, no icon. `headerStart` replaces "Title" as the first cell (D26 DP13: Discover's result count) and,
 * unlike the labels, is read out. `ordered` renders an `<ol>` (chart ranks, a release's track order).
 *
 * The list is a size container: in a narrow one (enlarged text on a phone) rows take two lines (PD180, D69).
 *
 * D60: `tracks` (the list's tracks, in order) makes its play queue: a row played from here goes on to the next track
 * with a preview, and back. `queueExtra` fills what the rows lack (a release page's creator and cover).
 */
export function TrackList({ label, variant, columns = ALL_TRACK_COLUMNS, ordered = false, headerStart, className, listClassName, tracks,
  queueExtra, children }: {
  label: string;
  variant: TrackListVariant;
  /** The `table` columns this page's data has (default: genre, released, length). */
  columns?: readonly TrackColumn[];
  ordered?: boolean;
  /** Content for the header row's first cell in place of "Title" (shown only where the header is, from page-lg). */
  headerStart?: ReactNode;
  className?: string;
  listClassName?: string;
  tracks?: readonly PlayableSource[];
  queueExtra?: Pick<PlayableSource, "creatorName" | "creatorSlug" | "coverUrl">;
  children: ReactNode;
}) {
  const List = ordered ? "ol" : "ul";
  const queue = useMemo(() => (tracks
    ? toQueue(tracks.map((t) => ({
        ...t,
        creatorName: t.creatorName ?? queueExtra?.creatorName,
        creatorSlug: t.creatorSlug ?? queueExtra?.creatorSlug,
        coverUrl: t.coverUrl ?? queueExtra?.coverUrl,
      })))
    : undefined), [tracks, queueExtra]);
  const context = useMemo(() => ({ variant, columns, queue }), [variant, columns, queue]);
  return (
    <TrackListContext.Provider value={context}>
      <div className={className}>
        {variant === "table" && (
          <div data-testid="track-list-header"
            className="hidden items-center gap-3 cursor-default border-b border-rule px-3 pb-2 text-xs font-normal text-muted-foreground page-lg:flex">
            {headerStart !== undefined
              ? <div className="min-w-0 flex-1">{headerStart}</div>
              : <span aria-hidden="true" className="flex-1">Title</span>}
            {columns.map((c) => <span key={c} aria-hidden="true" className={cn("shrink-0", COLUMN_CLASS[c])}>{COLUMN_LABEL[c]}</span>)}
            <span aria-hidden="true" className="w-11 shrink-0" />
          </div>
        )}
        <List aria-label={label} className={cn("divide-y divide-rule", variant !== "compact" && "@container", listClassName)}>{children}</List>
      </div>
    </TrackListContext.Provider>
  );
}
