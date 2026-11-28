import { Sparkles } from "lucide-react";
import type { PublicProvenance } from "../tracks.types";
import { VOCALS_LABELS } from "../tracks.types";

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

/** The per-role details behind the badge. */
export function ProvenancePanel({ provenance }: { provenance: PublicProvenance }) {
  const editing =
    provenance.humanEditing.length === 0 ? "None" : provenance.humanEditing.join(" and ");
  return (
    <section aria-labelledby="provenance-panel-heading" className="space-y-2 rounded-md border p-4">
      <h2 id="provenance-panel-heading" className="text-sm font-semibold">How this track was made</h2>
      <p className="text-sm">{provenance.summary}</p>
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        <dt className="text-muted-foreground">Generator</dt>
        <dd>{provenance.generatorName} ({provenance.generatorVersion})</dd>
        <dt className="text-muted-foreground">Vocals</dt>
        <dd>{VOCALS_LABELS[provenance.vocalsMode]}</dd>
        <dt className="text-muted-foreground">Human editing</dt>
        <dd>{editing}</dd>
      </dl>
      {provenance.disclosureText && <p className="text-sm text-muted-foreground">{provenance.disclosureText}</p>}
      <p className="text-xs text-muted-foreground">Declared by the creator. SynthCrate does not run AI detection.</p>
    </section>
  );
}
