import { Fragment } from "react";
import { Sparkles } from "lucide-react";
import type { PublicProvenance } from "../tracks.types";
import {
  CLASSIFICATION_EXPLANATIONS,
  CLASSIFICATION_LABELS,
  ORIGIN_SHORT_LABELS,
  PART_ORDER,
  PART_SHORT_LABELS,
  orderedParts,
} from "../provenanceParts";
import { ProvenanceLine } from "./ProvenanceLine";

/** The "Made with AI" badge on track cards and pages (risk-areas P2.4). Every track on SynthCrate declares it. */
export function ProvenanceBadge({ provenance }: { provenance: PublicProvenance }) {
  return (
    <span
      className="inline-flex items-center gap-1 rounded-full border px-2.5 py-0.5 text-xs font-semibold"
      data-tour="listener-provenance-badge"
      title={provenance.summary}
    >
      <Sparkles className="h-3 w-3" aria-hidden="true" />
      Made with AI: {provenance.generatorName}
    </span>
  );
}

/**
 * The "Declared by the creator" part of the track page's origin block (D39 LD1): the AS1 label with what it means, then
 * how each of the five parts was made (D31). Everything here is what the creator declared; the heading says so.
 * D58 (PD131): each part's row also draws its line (`aria-hidden`; the text is the truth), in a channel of its own (D64).
 * `seed` is the track's id, so the lines match the track's rows elsewhere. The list follows its own box, not the window: from
 * 26rem the line has a third column, from 14rem it sits under the value, and below that (enlarged text on a phone) name,
 * value and line are stacked.
 */
export function DeclaredPart({ provenance, headingId, seed = "" }: { provenance: PublicProvenance; headingId: string; seed?: string }) {
  const parts = orderedParts(provenance.parts);
  return (
    <div role="group" aria-labelledby={headingId} className="@container space-y-2">
      <h3 id={headingId} className="text-base font-semibold">Declared by the creator</h3>
      {provenance.classification && (
        <p className="text-sm">
          <span className="font-semibold">{CLASSIFICATION_LABELS[provenance.classification]}.</span>{" "}
          <span className="text-muted-foreground">{CLASSIFICATION_EXPLANATIONS[provenance.classification]}</span>
        </p>
      )}
      <dl data-tour="listener-provenance-lines" className="grid items-center gap-x-4 gap-y-1.5 text-sm @[14rem]:grid-cols-[auto_minmax(0,1fr)] @[26rem]:grid-cols-[auto_minmax(0,1fr)_auto]">
        <dt className="text-muted-foreground">Generator</dt>
        <dd className="@[26rem]:col-span-2">{provenance.generatorName} ({provenance.generatorVersion})</dd>
        {parts.map((p) => (
          <Fragment key={p.part}>
            <dt className="text-muted-foreground">{PART_SHORT_LABELS[p.part]}</dt>
            <dd>
              {ORIGIN_SHORT_LABELS[p.origin]}
              {p.toolName && <span className="text-muted-foreground"> ({p.toolName})</span>}
            </dd>
            <dd aria-hidden="true" className="surface-well flex h-6 w-full max-w-32 items-center rounded-sm px-2 @[14rem]:col-start-2 @[26rem]:col-start-auto @[26rem]:w-32">
              <ProvenanceLine origin={p.origin} seed={seed} index={PART_ORDER.indexOf(p.part)} pitch={12} width={112} className="h-3 w-full" />
            </dd>
          </Fragment>
        ))}
      </dl>
      {provenance.disclosureText && <p className="text-sm text-muted-foreground">{provenance.disclosureText}</p>}
    </div>
  );
}
