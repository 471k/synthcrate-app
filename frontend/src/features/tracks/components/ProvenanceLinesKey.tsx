import { FIVE_PARTS_HELP_HREF } from "@/shared/constants/help";
import { cn } from "@/shared/utils/cn";
import type { PartOrigin } from "@/features/tracks/tracks.types";
import { ORIGIN_SHORT_LABELS } from "@/features/tracks/provenanceParts";
import { ProvenanceLine } from "./ProvenanceLine";

/** The key's order (D58): AI, person, AI-assisted, none. */
const KEY_ORIGINS: PartOrigin[] = ["AiGenerated", "Human", "AiAssisted", "NotApplicable"];

/**
 * D58 (PD131): the key to the five lines, once per list page, before the list (Discover and the charts). Real text,
 * read out: a sentence and the four origins with their visible labels (`ORIGIN_SHORT_LABELS`); only the swatches are
 * decorative. PD156: the sentence says what the lines are, and a link opens the manual's section on the five parts. The
 * link is a 24 px target on a 16 px line (`-my-1 py-1`), so the key stays one line high.
 *
 * One line needs 784 px on Windows and about 795 px on Linux, whose text is wider. The charts' reading column is 736 px
 * (46rem), so between 45 and 51rem the gaps and swatches are smaller (704 px, about 715 px on Linux); narrower than that
 * the key wraps at its normal spacing.
 */
export function ProvenanceLinesKey({ className }: { className?: string }) {
  return (
    <div data-testid="provenance-lines-key" className={cn("@container text-xs text-muted-foreground", className)}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 @min-[45rem]:@max-[51rem]:gap-x-2">
        <p>Five lines show who made each part:</p>
        <ul className="flex flex-wrap items-center gap-x-4 gap-y-1 @min-[45rem]:@max-[51rem]:gap-x-2">
          {KEY_ORIGINS.map((origin) => (
            <li key={origin} className="flex items-center gap-1.5 @min-[45rem]:@max-[51rem]:gap-1">
              <ProvenanceLine origin={origin} seed="key" index={0} pitch={8} width={24}
                className="h-2 w-6 text-foreground @min-[45rem]:@max-[51rem]:w-4" />
              <span>{ORIGIN_SHORT_LABELS[origin]}</span>
            </li>
          ))}
        </ul>
        <a href={FIVE_PARTS_HELP_HREF}
          className="-my-1 rounded-sm py-1 text-link underline underline-offset-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
          What the five parts are
        </a>
      </div>
    </div>
  );
}
