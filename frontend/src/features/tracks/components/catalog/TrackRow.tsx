import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { CoverArt } from "@/shared/components/CoverArt";
import { PlayButton } from "@/features/player/components/PlayButton";
import { toQueueTrack } from "@/features/player/queue";
import { cn } from "@/shared/utils/cn";
import { formatDuration, formatReleaseDate } from "@/shared/utils/catalogFormat";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";
import { CLASSIFICATION_LABELS } from "@/features/tracks/provenanceParts";
import { ProvenanceLines } from "../ProvenanceLines";
import { parsePartOrigins } from "../provenanceLinePaths";
import { RowProvenance } from "./RowProvenance";
import { TrackRowActions } from "./TrackRowActions";
import { COLUMN_CLASS, useTrackList, type TrackColumn, type TrackListVariant } from "./trackListContext";

/**
 * What a row needs: a catalog row (`PublicCatalogTrack`) has every field; a release page's track has no creator, cover,
 * date or genre of its own, so those are optional. It does carry `aiClassification` (PD100, D49), so its row shows the tag.
 */
export type TrackRowTrack = Pick<PublicCatalogTrack, "id" | "title" | "slug" | "generatorName">
  & Partial<Omit<PublicCatalogTrack, "id" | "title" | "slug" | "generatorName">>;

/**
 * DA1 (D48): a column the list shows but this row has no value for. A dash for the eye and the column's name with
 * "not set" for screen readers, so no cell is blank under its header. Never a default and never a guess.
 */
function NotSet({ label }: { label: string }) {
  return (
    <>
      <span aria-hidden="true">—</span>
      <span className="sr-only">{label}: not set</span>
    </>
  );
}

/** D58: the parts column's strip: pitch 8 px, five lanes, 40 by 96 px. */
const COLUMN_PITCH = 8;
const COLUMN_WIDTH = 96;
/** D58: the strip under the creator line (compact rows, and table rows below page-lg): pitch 7 px, 35 px tall. */
const STACKED_PITCH = 7;
const STACKED_WIDTH = 160;

function Cell({ column, track }: { column: TrackColumn; track: TrackRowTrack }) {
  if (column === "parts") {
    // Decorative (aria-hidden): the words are in the row's provenance panel. No placeholder without provenance (D58).
    const origins = parsePartOrigins(track.partOrigins);
    return (
      <span data-testid="row-parts-cell" className={cn("flex shrink-0 items-center", COLUMN_CLASS[column])}>
        {origins && <ProvenanceLines origins={origins} seed={track.id} pitch={COLUMN_PITCH} width={COLUMN_WIDTH} className="h-10 w-24" />}
      </span>
    );
  }
  const base = cn("shrink-0 truncate tabular-nums", COLUMN_CLASS[column]);
  if (column === "genre") {
    return (
      <span className={base}>
        {track.genreName ? (
          <>
            <span className="sr-only">Genre: </span>
            {track.genreSlug ? (
              <Link to={`/genre/${track.genreSlug}`}
                className="relative z-10 rounded-sm hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
                {track.genreName}
              </Link>
            ) : track.genreName}
          </>
        ) : <NotSet label="Genre" />}
      </span>
    );
  }
  if (column === "released") {
    return (
      <span className={base}>
        {track.publishedAt
          ? <><span className="sr-only">Released </span>{formatReleaseDate(track.publishedAt)}</>
          : <NotSet label="Released" />}
      </span>
    );
  }
  return (
    <span className={base}>
      {track.durationMs != null
        ? <><span className="sr-only">Length </span>{formatDuration(track.durationMs)}</>
        : <NotSet label="Length" />}
    </span>
  );
}

/**
 * One catalog track row (D24 DP5, DP10, ui-reference §3). The whole row opens the track: the title link is stretched
 * over the row (its `::after` covers it), and the creator link, genre link, provenance button and actions button sit
 * above it (`relative z-10`), so they stay separate targets. The row link's name is the title alone. A `table` row
 * shows genre, release date and length from `page-lg`, for the columns its list has; below that, and always in a
 * `compact` row, they move into the actions menu. Text on the title can't be selected under the overlay (accepted).
 *
 * D48 (PD90, DA2): when the track's classification is known, a small text tag ("Fully AI" / "AI-assisted") follows the
 * title on the same line, in `table` and `compact` rows alike. It is plain text, not a control: it sits under the
 * stretched link, so a click on it opens the track, and it is not part of the link's name. The title truncates before
 * the tag does (`shrink-0`), and the tag is shorter than the title line, so the row keeps its height.
 *
 * D48-C2: the tag never squeezes the title out. The text column is a size container, and the tag shows only when that
 * column is at least 9.5rem wide (152 px: the widest tag, 81 px, its 8 px gap, and 63 px of title). Narrower than that
 * the row shows the title without the tag, and the label is still the first line of the provenance toggletip. Measured
 * columns: Discover, genre and creator rows at 360 are 156 px (tag shown); a chart row is 104 px at 360, 134 px at 390 and 128 px
 * from page-lg (title only: the tag alone would leave 15 to 45 px of title). A `plate` row follows the same rule.
 *
 * D58 (PD131, PD133): a row whose `partOrigins` parses draws the track's five lines. A `table` row whose list has the
 * "parts" column draws them in that column from `page-lg`; below that, in a `compact` row, and in a list without the
 * column, the strip sits under the creator line, the full width of the text column up to 20rem (D69, PP3). The strip is `aria-hidden`, not
 * focusable and under the stretched link (a click on it opens the track); the words are in the provenance panel.
 *
 * D60 (spec §4.5): a track with a preview (`hasPreview`) has a play control over its cover (`PlayButton`, 44 px, shown on
 * hover and focus, always on touch), or a visible one where the row has no cover (a release page). Its queue is the
 * list's (`TrackListContext`). The first track of a list's queue carries the listener tour's target. A track without a
 * preview shows its cover as before: no control, no disabled button.
 *
 * D64: a `plate` row (the home page's Top 10 and Hype 10) has a 48 px cover, then the title, the track's five lines in a
 * channel (the provenance button itself), a round play key and the actions menu, all visible without hovering. Below
 * `page-md` there is no room for the channel: the menu then says how the track was made, in words, first. The title keeps
 * at least 72 px at 320, and 120 px in the two columns from `page-lg`. In a list under 12rem wide, which only happens with
 * enlarged text on a phone, the cover goes and the play key and the menu take a second line.
 *
 * D69 (PD212): a `table` row does the same in a list under 17rem wide: rank and text first, then play, provenance and the
 * menu on a second line. The cover goes, and its play control becomes a visible button (`PlayButton`). Everything in the row
 * but the title adds up to 15rem, so under 12rem would be too late: at 150% text a chart's title had 0 to 6 px left. At
 * normal text no phone from 320 px is that narrow.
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
  const origins = parsePartOrigins(track.partOrigins);
  const inColumn = v === "table" && list.columns.includes("parts");
  const plate = v === "plate";
  const wraps = v === "table";
  const queueIndex = track.hasPreview && list.queue ? list.queue.findIndex((q) => q.id === track.id) : -1;
  const play = track.hasPreview ? (
    <PlayButton track={queueIndex >= 0 && list.queue ? list.queue[queueIndex] : toQueueTrack(track)}
      queue={queueIndex >= 0 && list.queue ? [...list.queue] : undefined} index={queueIndex >= 0 ? queueIndex : undefined}
      variant={plate ? "round" : showCover ? "overlay" : "standalone"} tourId={queueIndex === 0 ? "listener-play-button" : undefined}
      className={cn(wraps && !showCover && "@max-[17rem]:order-1")} />
  ) : null;

  const provenance = (
    <RowProvenance trackId={track.id} title={track.title} slug={track.slug} generatorName={track.generatorName} vocalsMode={track.vocalsMode}
      aiClassification={track.aiClassification} partOrigins={track.partOrigins} trigger={plate ? "lines" : "icon"}
      className={cn(wraps && "@max-[17rem]:order-1")} />
  );

  return (
    <li className={cn(
      "group relative flex items-center py-1.5 hover:bg-muted/40 focus-within:ring-2 focus-within:ring-inset focus-within:ring-ring",
      plate ? "min-h-16 gap-2 px-1 page-md:gap-3 page-md:px-2 @max-[12rem]:flex-wrap @max-[12rem]:justify-end" : "min-h-14 gap-3 px-3",
      wraps && "@max-[17rem]:flex-wrap @max-[17rem]:justify-end @max-[17rem]:gap-1 @max-[17rem]:px-0",
      className,
    )}>
      {leading}
      {plate ? <CoverArt url={track.coverUrl} size="row" placeholderKey={track.id} className="@max-[12rem]:hidden" /> : showCover ? (
        <div className={cn("relative h-10 w-10 shrink-0", wraps && (play ? "@max-[17rem]:order-1 @max-[17rem]:h-11 @max-[17rem]:w-11" : "@max-[17rem]:hidden"))}>
          <CoverArt url={track.coverUrl} size="sm" placeholderKey={track.id} className={cn(wraps && "@max-[17rem]:hidden")} />
          {play}
        </div>
      ) : play}
      {!plate && provenance}
      <div className={cn("@container min-w-0 flex-1", plate && "@max-[12rem]:basis-[calc(100%-2.5rem)]",
        wraps && (leading ? "@max-[17rem]:basis-[calc(100%-2.75rem)]" : "@max-[17rem]:basis-full"))}>
        <div className="flex min-w-0 items-center gap-2">
          <Link to={`/track/${track.slug}`} data-row-link=""
            className="min-w-0 truncate text-base font-semibold after:absolute after:inset-0 after:content-[''] focus-visible:outline-none">
            {track.title}
          </Link>
          {track.aiClassification && (
            <span data-testid="row-ai-tag"
              className="shrink-0 whitespace-nowrap rounded-full border border-border px-2 text-xs text-muted-foreground hidden @[9.5rem]:block">
              {CLASSIFICATION_LABELS[track.aiClassification]}
            </span>
          )}
        </div>
        {creator && (
          // The link's target is 24 px high (WCAG 2.5.8): it grows 8 px down, into the row's own space, so it doesn't
          // cover the title. The span's padding keeps `truncate` from cutting that off; its margin gives the space back.
          <span className="-mb-2 block truncate pb-2 text-xs text-muted-foreground">
            {track.creatorSlug ? (
              <Link to={`/artist/${track.creatorSlug}`}
                className="relative z-10 rounded-sm pb-2 hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
                {track.creatorName}
              </Link>
            ) : track.creatorName}
          </span>
        )}
        {origins && !plate && (
          <ProvenanceLines origins={origins} seed={track.id} pitch={STACKED_PITCH} width={STACKED_WIDTH}
            className={cn("mt-1 h-[35px] w-full max-w-80", inColumn && "page-lg:hidden")} />
        )}
      </div>
      {v === "table" && list.columns.length > 0 && (
        <div className="hidden items-center gap-3 text-sm text-muted-foreground page-lg:flex">
          {list.columns.map((c) => <Cell key={c} column={c} track={track} />)}
        </div>
      )}
      {plate && (
        <>
          <div className="hidden w-[132px] shrink-0 page-md:block">{provenance}</div>
          {/* A track without a preview leaves the place empty, so the channels stay in one line down the list. */}
          <div className="w-11 shrink-0">{play}</div>
        </>
      )}
      <TrackRowActions track={track} infoBlock={v === "table" ? "narrow" : "always"} sayHowMade={plate}
        className={cn(wraps && "@max-[17rem]:order-1")} />
    </li>
  );
}
