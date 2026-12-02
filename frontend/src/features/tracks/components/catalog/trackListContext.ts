import { createContext, useContext } from "react";

export type TrackListVariant = "table" | "compact";
/** The optional columns a `table` list shows from `page-lg` (D24 DP5). A page lists only the columns its data has. */
export type TrackColumn = "genre" | "released" | "length";
export const ALL_TRACK_COLUMNS: readonly TrackColumn[] = ["genre", "released", "length"];

export const COLUMN_LABEL: Record<TrackColumn, string> = { genre: "Genre", released: "Released", length: "Length" };

/** Column widths, shared by the header and every row so they line up. */
export const COLUMN_CLASS: Record<TrackColumn, string> = {
  genre: "w-36",
  released: "w-28",
  length: "w-12 text-right",
};

export interface TrackListContextValue {
  variant: TrackListVariant;
  columns: readonly TrackColumn[];
}

export const TrackListContext = createContext<TrackListContextValue>({ variant: "table", columns: ALL_TRACK_COLUMNS });

/** The list a `TrackRow` sits in: its variant and the columns it shows. */
export function useTrackList(): TrackListContextValue {
  return useContext(TrackListContext);
}
