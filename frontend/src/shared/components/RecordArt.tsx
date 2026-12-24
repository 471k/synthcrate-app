import { Link } from "react-router-dom";
import { CoverArt } from "@/shared/components/CoverArt";
import { cn } from "@/shared/utils/cn";

interface RecordArtProps {
  /** The release cover's public URL, or null when the release has none (a generated placeholder then). */
  coverUrl: string | null | undefined;
  /** What picks the placeholder's gradient: the release's slug where the page knows it, else the track's id. */
  placeholderKey?: string | null;
  /**
   * Whether the track this record shows is the one playing now (`selectTrackStatus(state, id) === "playing"`): not
   * loading, not paused, not another track. The rings turn only then.
   */
  playing: boolean;
  /** Names the sleeve ("Cover of …"). Leave it out where the title stands beside the record. */
  releaseTitle?: string;
  /** Where the sleeve links to (a track page's release). */
  to?: string;
  /** The first screen's cover: fetched before the page's other images. */
  priority?: boolean;
  className?: string;
}

/**
 * A release's cover as a record sleeve with its disc half out behind it (D64, PD161). Everything but the sleeve's image is
 * decoration: hidden from assistive technology, out of the pointer's way. Two rings of light, on the label and on the
 * rim, turn while the record's own track plays and stop where they are when it doesn't (PD163); below `page-md` they
 * always stand still. The rule is in `index.css` (`flare`), so there is no effect, no timer and no animation in script.
 *
 * WCAG 2.2.2: the motion runs only while the visitor plays the track, and Pause stops it.
 *
 * Sizes are shares of the width: the sleeve 67%, the disc 66% with its middle on the sleeve's edge. The rim's light
 * reaches 4.6% of the width past the box on the right, so the page's side padding must hold it (16 px: up to 21rem wide).
 */
export function RecordArt({ coverUrl, placeholderKey, playing, releaseTitle, to, priority, className }: RecordArtProps) {
  const sleeve = (
    <CoverArt url={coverUrl} size="lg" releaseTitle={releaseTitle} placeholderKey={placeholderKey} loading="eager"
      priority={priority} className="max-w-none shadow-2xl" />
  );
  const sleeveBox = "absolute left-0 top-1/2 w-[67%] -translate-y-1/2";
  return (
    <div data-testid="record-art" className={cn("relative aspect-[1.28/1] w-full", className)}>
      <div aria-hidden="true" data-testid="record-disc"
        className="pointer-events-none absolute right-0 top-1/2 aspect-square w-[66%] -translate-y-1/2">
        <div className="record-disc absolute inset-0" />
        <div className="absolute inset-[34%] rounded-full bg-primary" />
        <div className="absolute inset-[48%] rounded-full bg-background" />
        <div data-testid="record-flare-label" data-playing={playing}
          className="flare absolute inset-[25%] opacity-80 [mask-image:radial-gradient(closest-side,transparent_61%,#000_67%,transparent_100%)]" />
        {/* The box clips the turning square's corners, which would otherwise widen the page. */}
        <div className="absolute -inset-[7%] overflow-clip">
          <div data-testid="record-flare-rim" data-playing={playing}
            className="flare absolute inset-0 opacity-75 [--flare-turn:22s] [--flare-way:reverse] [mask-image:radial-gradient(closest-side,transparent_83%,#000_88.5%,transparent_100%)]" />
        </div>
      </div>
      {to ? (
        <Link to={to}
          className={cn(sleeveBox, "rounded-md focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background")}>
          {sleeve}
        </Link>
      ) : <div className={sleeveBox}>{sleeve}</div>}
    </div>
  );
}
