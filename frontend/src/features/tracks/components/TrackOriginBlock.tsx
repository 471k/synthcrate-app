import type { PublicAiDetection, PublicProvenance } from "../tracks.types";
import { DeclaredPart } from "./ProvenanceBadge";
import { DetectedPart } from "./AiDetectionPanel";

/**
 * "How this track was made" on a public track page (D39 LD1, LD2): one block, two labelled parts. First what the
 * creator declared (the label leads), then what the detector found (an automated estimate). Declared and detected stay
 * apart on purpose: every track is AI-made and the declaration is the gate (PD38). A track with no declaration shows
 * the detected part only.
 */
export function TrackOriginBlock({ provenance, detection, seed }: {
  provenance: PublicProvenance | null;
  detection: PublicAiDetection;
  /** D58: the track's id, the seed of its hand-drawn lines. */
  seed?: string;
}) {
  return (
    <section aria-labelledby="track-origin-heading" className="space-y-4 rounded-md border p-4">
      <h2 id="track-origin-heading" className="text-sm font-semibold">How this track was made</h2>
      {provenance && <DeclaredPart provenance={provenance} headingId="track-origin-declared" seed={seed} />}
      <div className={provenance ? "border-t pt-4" : undefined}>
        <DetectedPart detection={detection} headingId="track-origin-detected" />
      </div>
    </section>
  );
}
