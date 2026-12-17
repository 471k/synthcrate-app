import { cn } from "@/shared/utils/cn";
import type { PartOrigin } from "@/features/tracks/tracks.types";
import { laneCentre, laneSeed, laneStrokes } from "./provenanceLinePaths";
import { LaneStrokes } from "./ProvenanceLines";

/**
 * One part's line (the track page's list and the creator form's preview), drawn with the same paths as one lane of
 * `ProvenanceLines`. `origin` null (a part the creator hasn't chosen yet) draws a faint rule in `--color-rule`.
 */
export function ProvenanceLine({ origin, seed, index, pitch, width, className }: {
  origin: PartOrigin | null;
  seed: string;
  /** The part's index in `PART_ORDER`, so the line matches the same lane of the track's strip. */
  index: number;
  pitch: number;
  width: number;
  className?: string;
}) {
  return (
    <svg data-testid="provenance-line" data-origin={origin ?? "unset"} aria-hidden="true" focusable="false"
      viewBox={`0 0 ${width} ${pitch}`} preserveAspectRatio="none" className={cn("block overflow-visible", className)}>
      {origin === null ? (
        <path d={`M0 ${laneCentre(pitch)}H${width}`} data-kind="unset" className="text-rule" fill="none" stroke="currentColor"
          strokeWidth={1} vectorEffect="non-scaling-stroke" />
      ) : (
        <LaneStrokes strokes={laneStrokes(origin, laneSeed(seed, index), width, pitch)} />
      )}
    </svg>
  );
}
