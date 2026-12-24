import type { PublicAiDetection, PublicProvenance } from "../tracks.types";
import { DeclaredPart } from "./ProvenanceBadge";
import { DetectedPart } from "./AiDetectionPanel";
import { cn } from "@/shared/utils/cn";

const PLATE = "surface-plate min-w-0 rounded-xl border border-transparent bg-card p-4 page-md:p-5";

/**
 * "How this track was made" on a public track page (D39 LD1, LD2): one block, two labelled parts. First what the
 * creator declared (the label leads), then what the detector found (an automated estimate). Declared and detected stay
 * apart on purpose: every track is AI-made and the declaration is the gate (PD38). A track with no declaration shows
 * the detected part only. D64: each part is a plate of its own, side by side from `page-lg`.
 */
export function TrackOriginBlock({ provenance, detection, seed }: {
  provenance: PublicProvenance | null;
  detection: PublicAiDetection;
  /** D58: the track's id, the seed of its hand-drawn lines. */
  seed?: string;
}) {
  return (
    <section aria-labelledby="track-origin-heading" className="space-y-3">
      <h2 id="track-origin-heading" className="font-display text-2xl font-bold tracking-tight">How this track was made</h2>
      <div className={cn("grid gap-4", provenance && "page-lg:grid-cols-2")}>
        {provenance && (
          <div className={PLATE}><DeclaredPart provenance={provenance} headingId="track-origin-declared" seed={seed} /></div>
        )}
        <div className={PLATE}><DetectedPart detection={detection} headingId="track-origin-detected" /></div>
      </div>
    </section>
  );
}
