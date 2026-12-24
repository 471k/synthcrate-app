import type { ChartEntry } from "@/features/plays/plays.types";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

/** Why a track is on the home page's first screen (PD159). */
export type FeaturedKind = "number-one" | "staff-pick" | "newest";

export interface FeaturedTrack {
  kind: FeaturedKind;
  track: PublicCatalogTrack;
}

/** One of the home page's reads: `settled` once it has answered or failed. A failed one counts as empty. */
export interface FeaturedSource<T> {
  settled: boolean;
  items: T[];
}

/**
 * The home page's featured track (PD159, D64): this week's No. 1, else the first staff pick, else the newest track.
 * No. 1 is the entry whose rank is 1, never "the first one in the list": when the No. 1 is taken down it leaves the
 * chart, and the next source is used, not rank 2.
 *
 * The first screen raises the reward for faked plays. Plays don't count yet (`Plays:IngestionEnabled` is off, N47), so
 * for now this is usually a staff pick or a new track; the charts' fraud filters come before this when they do.
 */
export function pickFeaturedTrack(top: ChartEntry[], picks: ChartEntry[], latest: PublicCatalogTrack[]): FeaturedTrack | null {
  const first = top.find((entry) => entry.rank === 1);
  if (first) return { kind: "number-one", track: first.track };
  if (picks.length > 0) return { kind: "staff-pick", track: picks[0].track };
  if (latest.length > 0) return { kind: "newest", track: latest[0] };
  return null;
}

/**
 * The same choice from reads that are still on their way: `undefined` until every better source has settled, so the first
 * screen never shows one track and then swaps it for another.
 */
export function featuredWhenSettled(
  top: FeaturedSource<ChartEntry>,
  picks: FeaturedSource<ChartEntry>,
  latest: FeaturedSource<PublicCatalogTrack>,
): FeaturedTrack | null | undefined {
  if (!top.settled) return undefined;
  const fromTop = pickFeaturedTrack(top.items, [], []);
  if (fromTop) return fromTop;
  if (!picks.settled) return undefined;
  const fromPicks = pickFeaturedTrack([], picks.items, []);
  if (fromPicks) return fromPicks;
  return latest.settled ? pickFeaturedTrack([], [], latest.items) : undefined;
}
