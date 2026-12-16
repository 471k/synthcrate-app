import { Fragment, useEffect, useId, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { Sparkles } from "lucide-react";
import { cn } from "@/shared/utils/cn";
import { VOCALS_LABELS, type AiClassification, type VocalsMode } from "@/features/tracks/tracks.types";
import { CLASSIFICATION_LABELS, ORIGIN_SHORT_LABELS, PART_ORDER, PART_SHORT_LABELS } from "@/features/tracks/provenanceParts";
import { parsePartOrigins } from "../provenanceLinePaths";

const FOCUSABLE = "a[href], button, input, select, textarea, [tabindex]";

/**
 * The compact provenance toggletip in a track row (D24 DP6, ui-reference §3 and §15): a 44 px icon button before the
 * title that opens a short panel saying whether the track is Fully AI or AI-assisted (D37 AI2, first when known), which AI
 * made it, its vocals, that the creator declared it, and a link
 * to the track page's full account. Built from a button and a panel (no popover package). Escape and an outside click
 * close it and return focus to the button; Tab moves into the link. Renders nothing when the track has no generator.
 * D58: when the row's `partOrigins` parses, the panel also lists the five parts and how each was made, the words for
 * the row's five lines (which are `aria-hidden`), with the track page's labels.
 */
export function RowProvenance({ title, slug, generatorName, vocalsMode, aiClassification, partOrigins }: {
  title: string;
  slug: string;
  generatorName: string | null;
  vocalsMode?: VocalsMode | null;
  aiClassification?: AiClassification | null;
  partOrigins?: string | null;
}) {
  const [open, setOpen] = useState(false);
  const origins = parsePartOrigins(partOrigins);
  const containerRef = useRef<HTMLDivElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const panelId = useId();

  // Outside click and Escape close the panel. Approved useEffect: DOM event listeners, not data fetching.
  useEffect(() => {
    if (!open) return;
    function onPointerDown(e: MouseEvent) {
      if (containerRef.current?.contains(e.target as Node)) return;
      setOpen(false);
      // Back to the button, unless the click landed on something that takes focus itself.
      const target = e.target instanceof Element ? e.target : null;
      if (!target?.closest(FOCUSABLE)) setTimeout(() => buttonRef.current?.focus(), 0);
    }
    function onKeyDown(e: KeyboardEvent) {
      if (e.key !== "Escape") return;
      setOpen(false);
      buttonRef.current?.focus();
    }
    document.addEventListener("mousedown", onPointerDown);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("mousedown", onPointerDown);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [open]);

  if (!generatorName) return null;

  return (
    // Raised above the next rows while open, and kept under the sticky site header (z-100).
    <div ref={containerRef} className={cn("relative shrink-0", open ? "z-[60]" : "z-10")}>
      <button
        ref={buttonRef}
        type="button"
        aria-label={`How ${title} was made`}
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((v) => !v)}
        className="-mx-2 inline-flex h-11 w-11 items-center justify-center rounded-md text-muted-foreground hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
      >
        <Sparkles className="h-4 w-4" aria-hidden="true" />
      </button>
      {open && (
        <div
          id={panelId}
          role="group"
          aria-label="How this track was made"
          className="absolute left-0 top-full mt-1 w-64 max-w-[calc(100vw-2rem)] space-y-1 rounded-md border bg-popover p-3 text-sm text-popover-foreground shadow-md"
        >
          {aiClassification && <p className="font-medium">{CLASSIFICATION_LABELS[aiClassification]}</p>}
          {origins && (
            <dl data-testid="row-provenance-parts" className="grid grid-cols-[auto_1fr] gap-x-3 text-xs">
              {PART_ORDER.map((part) => (
                <Fragment key={part}>
                  <dt className="text-muted-foreground">{PART_SHORT_LABELS[part]}</dt>
                  <dd>{ORIGIN_SHORT_LABELS[origins[part]]}</dd>
                </Fragment>
              ))}
            </dl>
          )}
          <p className="font-medium">Made with {generatorName}</p>
          {vocalsMode && <p>{VOCALS_LABELS[vocalsMode]}</p>}
          <p className="text-xs text-muted-foreground">Declared by the creator</p>
          <p className="pt-1">
            <Link to={`/track/${slug}`} className="text-link underline underline-offset-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
              How this track was made
            </Link>
          </p>
        </div>
      )}
    </div>
  );
}
