import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { CoverArt } from "@/shared/components/CoverArt";
import { cn } from "@/shared/utils/cn";
import { formatDuration, formatReleaseDate } from "@/shared/utils/catalogFormat";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";
import { RowProvenance } from "./RowProvenance";
import { TrackRowActions } from "./TrackRowActions";
import { COLUMN_CLASS, useTrackList, type TrackColumn, type TrackListVariant } from "./trackListContext";

/**
 * What a row needs: a catalog row (`PublicCatalogTrack`) has every field; a release page's track has no creator, cover,
 * date or genre of its own, so those are optional.
 */
export type TrackRowTrack = Pick<PublicCatalogTrack, "id" | "title" | "slug" | "generatorName">
  & Partial<Omit<PublicCatalogTrack, "id" | "title" | "slug" | "generatorName">>;

function Cell({ column, track }: { column: TrackColumn; track: TrackRowTrack }) {
  const base = cn("shrink-0 truncate tabular-nums", COLUMN_CLASS[column]);
  if (column === "genre") {
    return (
      <span className={base}>
        {track.genreName && (
          <>
            <span className="sr-only">Genre: </span>
            {track.genreSlug ? (
              <Link to={`/genre/${track.genreSlug}`}
                className="relative z-10 rounded-sm hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
                {track.genreName}
              </Link>
            ) : track.genreName}
          </>
        )}
      </span>
    );
  }
  if (column === "released") {
    return <span className={base}>{track.publishedAt && <><span className="sr-only">Released </span>{formatReleaseDate(track.publishedAt)}</>}</span>;
  }
  return <span className={base}>{track.durationMs != null && <><span className="sr-only">Length </span>{formatDuration(track.durationMs)}</>}</span>;
}

/**
 * One catalog track row (D24 DP5, DP10, ui-reference §3). The whole row opens the track: the title link is stretched
 * over the row (its `::after` covers it), and the creator link, genre link, provenance button and actions button sit
 * above it (`relative z-10`), so they stay separate targets. The row link's name is the title alone. A `table` row
 * shows genre, release date and length from `page-lg`, for the columns its list has; below that, and always in a
 * `compact` row, they move into the actions menu. Text on the title can't be selected under the overlay (accepted).
 */
export function TrackRow({ track, variant, leading, showCover = true, showCreator = true, className }: {
  track: TrackRowTrack;
  /** Defaults to the surrounding `TrackList`'s variant. */
  variant?: TrackListVariant;
  /** Before the cover: rank and movement on charts, the track number on a release. */
  leading?: ReactNode;
  showCover?: boolean;
  showCreator?: boolean;
  className?: string;
}) {
  const list = useTrackList();
  const v = variant ?? list.variant;
  const creator = showCreator && track.creatorName;

  return (
    <li className={cn(
      "relative flex min-h-14 items-center gap-3 px-3 py-1.5 hover:bg-muted/40 focus-within:ring-2 focus-within:ring-inset focus-within:ring-ring",
      className,
    )}>
      {leading}
      {showCover && <CoverArt url={track.coverUrl} size="sm" />}
      <RowProvenance title={track.title} slug={track.slug} generatorName={track.generatorName} vocalsMode={track.vocalsMode}
        aiClassification={track.aiClassification} />
      <div className="min-w-0 flex-1">
        <Link to={`/track/${track.slug}`} data-row-link=""
          className="block truncate text-base font-semibold after:absolute after:inset-0 after:content-[''] focus-visible:outline-none">
          {track.title}
        </Link>
        {creator && (
          <span className="block truncate text-xs text-muted-foreground">
            {track.creatorSlug ? (
              <Link to={`/artist/${track.creatorSlug}`}
                className="relative z-10 rounded-sm hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
                {track.creatorName}
              </Link>
            ) : track.creatorName}
          </span>
        )}
      </div>
      {v === "table" && list.columns.length > 0 && (
        <div className="hidden items-center gap-3 text-sm text-muted-foreground page-lg:flex">
          {list.columns.map((c) => <Cell key={c} column={c} track={track} />)}
        </div>
      )}
      <TrackRowActions track={track} infoBlock={v === "compact" ? "always" : "narrow"} />
    </li>
  );
}
