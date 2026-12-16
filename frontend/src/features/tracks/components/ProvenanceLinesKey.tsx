import { cn } from "@/shared/utils/cn";
import type { PartOrigin } from "@/features/tracks/tracks.types";
import { ORIGIN_SHORT_LABELS } from "@/features/tracks/provenanceParts";
import { ProvenanceLine } from "./ProvenanceLine";

/** The key's order (D58): AI, person, AI-assisted, none. */
const KEY_ORIGINS: PartOrigin[] = ["AiGenerated", "Human", "AiAssisted", "NotApplicable"];

/**
 * D58 (PD131): the key to the five lines, once per list page, before the list (Discover and the charts). Real text,
 * read out: a sentence and the four origins with their visible labels (`ORIGIN_SHORT_LABELS`); only the swatches are
 * decorative.
 */
export function ProvenanceLinesKey({ className }: { className?: string }) {
  return (
    <div data-testid="provenance-lines-key"
      className={cn("flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground", className)}>
      <p>Five lines per track.</p>
      <ul className="flex flex-wrap items-center gap-x-4 gap-y-1">
        {KEY_ORIGINS.map((origin) => (
          <li key={origin} className="flex items-center gap-1.5">
            <ProvenanceLine origin={origin} seed="key" index={0} pitch={8} width={24} className="h-2 w-6 text-foreground" />
            <span>{ORIGIN_SHORT_LABELS[origin]}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}
