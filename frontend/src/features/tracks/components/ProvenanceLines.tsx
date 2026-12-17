import { cn } from "@/shared/utils/cn";
import { PART_ORDER, type PartOrigins } from "@/features/tracks/provenanceParts";
import { laneSeed, laneStrokes, type LaneStroke, type StrokeKind } from "./provenanceLinePaths";

/**
 * The token class of each stroke: AI blue, person orange; a tick takes the inherited ink (`currentColor`). Under forced
 * colours the strokes take the system text colour (Chromium doesn't force `color` inside an SVG); weight and shape
 * still tell AI from a person there (PD133).
 */
const KIND_CLASS: Record<StrokeKind, string | undefined> = {
  ai: "text-line-ai forced-colors:text-[CanvasText]",
  person: "text-line-person forced-colors:text-[CanvasText]",
  tick: undefined,
};

/** The strokes of one lane, as paths. Widths are SVG attributes in CSS px (`non-scaling-stroke`), never `style`. */
export function LaneStrokes({ strokes, y = 0 }: { strokes: LaneStroke[]; y?: number }) {
  return (
    <g transform={y === 0 ? undefined : `translate(0 ${y})`}>
      {strokes.map((s, i) => (
        <path key={i} d={s.d} data-kind={s.kind} className={KIND_CLASS[s.kind]} fill="none" stroke="currentColor"
          strokeWidth={s.strokeWidth} strokeLinecap="round" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
      ))}
    </g>
  );
}

/**
 * D58 (PD131, PD133): a track's five lines, one lane per part in `PART_ORDER` (composition, lyrics, vocals,
 * instruments, mixing and mastering). Decorative: the same facts are always in words nearby (the row's provenance
 * panel, the track page's list), so the strip is `aria-hidden` and can't take focus. One SVG, no script, no layout
 * measurement: `viewBox` is `width` by five pitches and stretches to the element's box (`preserveAspectRatio="none"`),
 * while strokes keep their CSS px width. Size the element with classes to `5 × pitch` px tall.
 */
export function ProvenanceLines({ origins, seed, pitch, width, className }: {
  origins: PartOrigins;
  /** The track's id: the hand-drawn lines' shape follows from it. */
  seed: string;
  /** The lane height in CSS px. */
  pitch: number;
  /** The drawing's nominal width in CSS px (the number of wobbles follows from it). */
  width: number;
  className?: string;
}) {
  return (
    <svg data-testid="provenance-lines" aria-hidden="true" focusable="false" viewBox={`0 0 ${width} ${pitch * PART_ORDER.length}`}
      preserveAspectRatio="none" className={cn("block overflow-visible", className)}>
      {PART_ORDER.map((part, i) => (
        <LaneStrokes key={part} y={i * pitch} strokes={laneStrokes(origins[part], laneSeed(seed, i), width, pitch)} />
      ))}
    </svg>
  );
}
