/** Play counts, charts and staff picks (risk-areas P4). Mirrors SynthCrate.Contracts PlayResponses. */
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

export interface TrackStats {
  trackId: string;
  qualifiedPlays: number;
  chartEligiblePlays: number;
  filteredAsAutomated: number;
  duplicates: number;
  ownPlays: number;
  belowThreshold: number;
  notCountedTowardCharts: number;
  whileNotVisible: number;
  firstDay: string | null;
  lastDay: string | null;
}

export interface PlayExclusionCount {
  reason: string;
  count: number;
}

export interface TrackPlayExclusions {
  trackId: string;
  qualifiedPlays: number;
  chartEligiblePlays: number;
  exclusions: PlayExclusionCount[];
}

/** A chart row's track: the same contract as every catalog row (`ChartTrackResponse`, D24 DP3). */
export type ChartTrack = PublicCatalogTrack;

export interface ChartEntry {
  rank: number;
  previousRank: number | null;
  track: ChartTrack;
}

export interface Chart {
  chartType: string;
  genreSlug: string | null;
  periodStart: string | null;
  periodEnd: string | null;
  version: number | null;
  computedAt: string | null;
  entries: ChartEntry[];
  nextCursor: number | null;
}

export interface StaffPick {
  id: string;
  sortOrder: number;
  addedAt: string;
  track: ChartTrack;
  isPubliclyVisible: boolean;
}

/** URL slugs the API accepts for each chart. */
export const CHART_SLUGS = ["top-100", "hype", "staff-picks", "genre-top-100"] as const;
export type ChartSlug = (typeof CHART_SLUGS)[number];

export const CHART_TITLES: Record<ChartSlug, string> = {
  "top-100": "Top 100",
  hype: "Hype",
  "staff-picks": "Staff picks",
  "genre-top-100": "Genre Top 100",
};

export const CHART_DESCRIPTIONS: Record<ChartSlug, string> = {
  "top-100": "The tracks the most different listeners played this week.",
  hype: "The week's top tracks from emerging creators.",
  "staff-picks": "Tracks chosen by the SynthCrate team.",
  "genre-top-100": "The week's top tracks in one genre.",
};

export function isChartSlug(value: string): value is ChartSlug {
  return (CHART_SLUGS as readonly string[]).includes(value);
}

/** `POST /api/v1/plays/start` (D60 P4): the player's source is always "Web". */
export interface StartPlayRequest {
  trackId: string;
  source: "Web";
}

/** A signed play token; send it back with `completePlay` before it expires. */
export interface StartPlayResponse {
  playToken: string;
  expiresAt: string;
}

/** `POST /api/v1/plays/complete`: the measured listening time, not the clip position. */
export interface CompletePlayRequest {
  playToken: string;
  listenedMs: number;
  clientEventId: string;
}

/** The charts with a page of their own (PD160), in the order every menu lists them. A genre's chart opens from its genre. */
export const WEEKLY_CHARTS: readonly ChartSlug[] = ["top-100", "hype", "staff-picks"];
