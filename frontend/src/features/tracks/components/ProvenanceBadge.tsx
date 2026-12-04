import { Fragment } from "react";
import { Sparkles } from "lucide-react";
import type { PublicProvenance } from "../tracks.types";
import {
  CLASSIFICATION_EXPLANATIONS,
  CLASSIFICATION_LABELS,
  ORIGIN_SHORT_LABELS,
  PART_SHORT_LABELS,
  orderedParts,
} from "../provenanceParts";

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
 * The details behind the badge: the AS1 label with what it means, then how each of the five parts was made (D31).
 * Everything here is what the creator declared.
 */
export function ProvenancePanel({ provenance }: { provenance: PublicProvenance }) {
  const parts = orderedParts(provenance.parts);
  return (
    <section aria-labelledby="provenance-panel-heading" className="space-y-2 rounded-md border p-4">
      <h2 id="provenance-panel-heading" className="text-sm font-semibold">How this track was made</h2>
      {provenance.classification && (
        <p className="text-sm">
          <span className="font-semibold">{CLASSIFICATION_LABELS[provenance.classification]}.</span>{" "}
          <span className="text-muted-foreground">{CLASSIFICATION_EXPLANATIONS[provenance.classification]}</span>
        </p>
      )}
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        <dt className="text-muted-foreground">Generator</dt>
        <dd>{provenance.generatorName} ({provenance.generatorVersion})</dd>
        {parts.map((p) => (
          <Fragment key={p.part}>
            <dt className="text-muted-foreground">{PART_SHORT_LABELS[p.part]}</dt>
            <dd>
              {ORIGIN_SHORT_LABELS[p.origin]}
              {p.toolName && <span className="text-muted-foreground"> ({p.toolName})</span>}
            </dd>
          </Fragment>
        ))}
      </dl>
      {provenance.disclosureText && <p className="text-sm text-muted-foreground">{provenance.disclosureText}</p>}
      <p className="text-xs text-muted-foreground">Declared by the creator.</p>
    </section>
  );
}
