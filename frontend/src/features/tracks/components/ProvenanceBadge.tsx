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
 * D58 (PD131): each part's row also draws its line (`aria-hidden`; the text is the truth), in a third column from `sm`
 * and under the value below it. `seed` is the track's id, so the lines match the track's rows elsewhere.
 */
export function DeclaredPart({ provenance, headingId, seed = "" }: { provenance: PublicProvenance; headingId: string; seed?: string }) {
  const parts = orderedParts(provenance.parts);
  return (
    <div role="group" aria-labelledby={headingId} className="space-y-2">
      <h3 id={headingId} className="text-sm font-semibold">Declared by the creator</h3>
      {provenance.classification && (
        <p className="text-sm">
          <span className="font-semibold">{CLASSIFICATION_LABELS[provenance.classification]}.</span>{" "}
          <span className="text-muted-foreground">{CLASSIFICATION_EXPLANATIONS[provenance.classification]}</span>
        </p>
      )}
      <dl data-tour="listener-provenance-lines" className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm sm:grid-cols-[auto_1fr_auto]">
        <dt className="text-muted-foreground">Generator</dt>
        <dd className="sm:col-span-2">{provenance.generatorName} ({provenance.generatorVersion})</dd>
        {parts.map((p) => (
          <Fragment key={p.part}>
            <dt className="text-muted-foreground">{PART_SHORT_LABELS[p.part]}</dt>
            <dd>
              {ORIGIN_SHORT_LABELS[p.origin]}
              {p.toolName && <span className="text-muted-foreground"> ({p.toolName})</span>}
            </dd>
            <dd aria-hidden="true" className="col-start-2 flex items-center sm:col-start-auto">
              <ProvenanceLine origin={p.origin} seed={seed} index={PART_ORDER.indexOf(p.part)} pitch={12} width={96} className="h-3 w-24" />
            </dd>
          </Fragment>
        ))}
      </dl>
      {provenance.disclosureText && <p className="text-sm text-muted-foreground">{provenance.disclosureText}</p>}
    </div>
  );
}
