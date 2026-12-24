import { useMemo } from "react";
import { Link } from "react-router-dom";
import { CoverArt } from "@/shared/components/CoverArt";
import { Skeleton } from "@/shared/components/ui/skeleton";
import { cn } from "@/shared/utils/cn";
import { PlayButton } from "@/features/player/components/PlayButton";
import { toQueue, toQueueTrack } from "@/features/player/queue";
import { CLASSIFICATION_LABELS } from "@/features/tracks/provenanceParts";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

/** The box and the scrolling list, shared with the loading state so nothing moves when the tracks arrive. */
const CRATE = "surface-well rounded-xl";
const LIST = "flex gap-4 p-3 page-md:gap-5 page-md:p-4";
const ITEM = "w-[150px] shrink-0 page-md:w-[176px]";

/**
 * A crate of records (D64, PD158): tracks side by side in a channel cut into the page, which scrolls sideways. Each one is
 * a square cover with the top of its disc showing behind it, then the title, the creator and how the track was made
 * ("Fully AI" / "AI-assisted"). The whole item opens the track (the title's link is stretched over it); the creator and
 * the play button are targets of their own. The crate is the play queue.
 *
 * It scrolls by touch, by its thin scrollbar and by keyboard: focusing an item brings it into view. No arrows, no
 * autoplay and no movement on hover. Share and Report are on the track's page.
 */
export function TrackCrate({ label, tracks }: { label: string; tracks: PublicCatalogTrack[] }) {
  const queue = useMemo(() => toQueue(tracks), [tracks]);
  return (
    <div className={CRATE}>
      <ul aria-label={label} data-testid="track-crate"
        className={cn(LIST, "relative overflow-x-auto overscroll-x-contain scroll-px-4 [scrollbar-color:var(--color-border)_transparent] [scrollbar-width:thin]")}>
        {tracks.map((track) => {
          const index = queue.findIndex((q) => q.id === track.id);
          return (
            <li key={track.id} className={cn(ITEM, "group relative rounded-md focus-within:ring-2 focus-within:ring-ring")}>
              <div className="relative pt-8">
                <div aria-hidden="true" className="record-disc pointer-events-none absolute inset-x-[7%] top-0 aspect-square" />
                <div className="relative">
                  <CoverArt url={track.coverUrl} size="lg" placeholderKey={track.id} className="max-w-none" />
                  {track.hasPreview && (
                    <PlayButton variant="overlay" className="bottom-2 left-auto right-2 top-auto"
                      track={index >= 0 ? queue[index] : toQueueTrack(track)} queue={index >= 0 ? queue : undefined}
                      index={index >= 0 ? index : undefined} />
                  )}
                </div>
              </div>
              <Link to={`/track/${track.slug}`} data-row-link=""
                className="mt-2 block truncate text-sm font-semibold leading-5 after:absolute after:inset-0 after:content-[''] focus-visible:outline-hidden">
                {track.title}
              </Link>
              <span className="block h-6 truncate text-xs leading-6 text-muted-foreground">
                {track.creatorSlug ? (
                  <Link to={`/artist/${track.creatorSlug}`}
                    className="relative z-10 inline-block max-w-full truncate rounded-sm align-top hover:text-foreground hover:underline focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring">
                    {track.creatorName}
                  </Link>
                ) : track.creatorName}
              </span>
              <span className="block h-4 text-xs leading-4 text-muted-foreground">
                {track.aiClassification && CLASSIFICATION_LABELS[track.aiClassification]}
              </span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

/** Loading: the same boxes at the same heights. */
export function TrackCrateSkeleton({ label, items = 7 }: { label: string; items?: number }) {
  return (
    <div role="status" aria-label={label} data-testid="track-crate-skeleton" className={CRATE}>
      <span className="sr-only">{label}…</span>
      <div aria-hidden="true" className={cn(LIST, "overflow-x-hidden [scrollbar-width:thin]")}>
        {Array.from({ length: items }, (_, i) => (
          <div key={i} className={ITEM}>
            <div className="pt-8"><Skeleton className="aspect-square w-full" /></div>
            <div className="mt-2 flex h-5 items-center"><Skeleton className="h-3.5 w-4/5" /></div>
            <div className="flex h-6 items-center"><Skeleton className="h-3 w-1/2" /></div>
            <div className="flex h-4 items-center"><Skeleton className="h-3 w-2/5" /></div>
          </div>
        ))}
      </div>
    </div>
  );
}
