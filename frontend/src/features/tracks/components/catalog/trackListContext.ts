import { createContext, useContext } from "react";
import type { QueueTrack } from "@/features/player/player.types";

/**
 * `table`: the catalog's lists, with columns from page-lg. `compact`: a short list with no columns. `plate` (D64): the home
 * page's charts, on a raised panel: a larger cover, the five lines in a channel and the play button at the row's end.
 */
export type TrackListVariant = "table" | "compact" | "plate";
/**
 * The optional columns a `table` list shows from `page-lg` (D24 DP5). A page lists only the columns its data has.
 * D58 (PD131): "parts" is the track's five lines, first among the columns; a list without it draws the lines under the
 * creator line instead.
 */
export type TrackColumn = "parts" | "genre" | "released" | "length";
export const ALL_TRACK_COLUMNS: readonly TrackColumn[] = ["parts", "genre", "released", "length"];
/**
 * D58-C3: the columns of a list whose text column would fall under 9.5rem (152 px, D48-C2) at page-lg with the parts
 * column: the charts (20 px) and a creator page (116 px). Their rows draw the five lines under the creator line at
 * every width instead.
 */
export const COLUMNS_WITHOUT_PARTS: readonly TrackColumn[] = ["genre", "released", "length"];

/** D58: "Parts" is the column word the prompt proposed (open question for the owner of copy; a one-line change). */
export const COLUMN_LABEL: Record<TrackColumn, string> = { parts: "Parts", genre: "Genre", released: "Released", length: "Length" };

/** Column widths, shared by the header and every row so they line up. */
export const COLUMN_CLASS: Record<TrackColumn, string> = {
  parts: "w-24",
  genre: "w-36",
  released: "w-28",
  length: "w-12 text-right",
};

export interface TrackListContextValue {
  variant: TrackListVariant;
  columns: readonly TrackColumn[];
  /**
   * D60: the list's play queue (its tracks with a preview, in order). A row played from the list plays the rest of it
   * with next and previous; a row outside any queue plays alone.
   */
  queue?: readonly QueueTrack[];
}

export const TrackListContext = createContext<TrackListContextValue>({ variant: "table", columns: ALL_TRACK_COLUMNS });

/** The list a `TrackRow` sits in: its variant, the columns it shows and its play queue. */
export function useTrackList(): TrackListContextValue {
  return useContext(TrackListContext);
}
