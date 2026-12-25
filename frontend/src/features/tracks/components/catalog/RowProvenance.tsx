import { Fragment, useEffect, useId, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { Sparkles } from "lucide-react";
import { cn } from "@/shared/utils/cn";
import { VOCALS_LABELS, type AiClassification, type VocalsMode } from "@/features/tracks/tracks.types";
import { CLASSIFICATION_LABELS, ORIGIN_SHORT_LABELS, PART_ORDER, PART_SHORT_LABELS } from "@/features/tracks/provenanceParts";
import { ProvenanceLines } from "../ProvenanceLines";
import { parsePartOrigins } from "../provenanceLinePaths";

const FOCUSABLE = "a[href], button, input, select, textarea, [tabindex]";
/** The lines in a plate row's channel: five lanes of 7 px, 116 px wide (the button less its padding). */
const LINES_PITCH = 7;
const LINES_WIDTH = 116;

/**
 * The compact provenance toggletip in a track row (D24 DP6, ui-reference §3 and §15): a 44 px icon button before the
 * title that opens a short panel saying whether the track is Fully AI or AI-assisted (D37 AI2, first when known), which AI
 * made it, its vocals, that the creator declared it, and a link
 * to the track page's full account. Built from a button and a panel (no popover package). Escape and an outside click
 * close it and return focus to the button; Tab moves into the link. Renders nothing when the track has no generator.
 * D58: when the row's `partOrigins` parses, the panel also lists the five parts and how each was made, the words for
 * the row's five lines (which are `aria-hidden`), with the track page's labels.
 *
 * D62: the button's name also shows, as a small label under the icon, while a mouse or pen points at it or the keyboard
 * focuses it (WCAG 1.4.13: Escape hides it, the pointer can move onto it, nothing times it out). It is `aria-hidden`
 * (the button already has that name), never shown by touch, and gone while the panel is open. Its widths fit the
 * narrowest places a row is drawn: 144 px to the screen's edge in a chart at 320, 245 px in the home page's third column
 * at 1100.
 *
 * D64: `trigger="lines"` draws the button as the track's five lines in a channel (a row on a plate) instead of the icon:
 * same name, same panel. A track whose lines can't be drawn keeps the icon, in the same box.
 */
export function RowProvenance({ trackId, title, slug, generatorName, vocalsMode, aiClassification, partOrigins, trigger = "icon", className }: {
  /** The seed of the hand-drawn lines (`trigger="lines"`), so they match the track's lines elsewhere. */
  trackId?: string;
  title: string;
  slug: string;
  generatorName: string | null;
  vocalsMode?: VocalsMode | null;
  aiClassification?: AiClassification | null;
  partOrigins?: string | null;
  trigger?: "icon" | "lines";
  className?: string;
}) {
  const [open, setOpen] = useState(false);
  const [named, setNamed] = useState(false);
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

  // Escape hides the label wherever the focus is (a mouse may be showing it). Approved useEffect: keyboard event.
  useEffect(() => {
    if (!named) return;
    function onEscape(e: KeyboardEvent) {
      if (e.key === "Escape") setNamed(false);
    }
    document.addEventListener("keydown", onEscape);
    return () => document.removeEventListener("keydown", onEscape);
  }, [named]);

  if (!generatorName) return null;
  const name = `How ${title} was made`;
  const showName = named && !open;

  return (
    // Raised above the next rows while something hangs from it, and kept under the sticky site header (z-100).
    <div ref={containerRef} className={cn("relative shrink-0", open || showName ? "z-[60]" : "z-10", className)}
      onPointerEnter={(e) => { if (e.pointerType !== "touch") setNamed(true); }}
      onPointerLeave={() => setNamed(false)}>
      <button
        ref={buttonRef}
        type="button"
        aria-label={name}
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => { setNamed(false); setOpen((v) => !v); }}
        onFocus={(e) => { if (e.currentTarget.matches(":focus-visible")) setNamed(true); }}
        onBlur={() => setNamed(false)}
        className={cn(
          "inline-flex items-center justify-center rounded-md text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
          trigger === "lines"
            ? "surface-well h-[46px] w-[132px] px-2 hover:bg-muted forced-colors:border"
            : "-mx-2 h-11 w-11 hover:bg-accent hover:text-accent-foreground",
        )}
      >
        {trigger === "lines" && origins
          ? <ProvenanceLines origins={origins} seed={trackId ?? slug} pitch={LINES_PITCH} width={LINES_WIDTH} className="h-[35px] w-full text-foreground" />
          : <Sparkles className="h-4 w-4" aria-hidden="true" />}
      </button>
      {showName && (
        <span data-testid="row-provenance-name" aria-hidden="true"
          className="absolute left-0 top-full w-max max-w-32 break-words rounded-md border bg-popover px-2 py-1 text-xs text-popover-foreground shadow-md page-md:max-w-56">
          {name}
        </span>
      )}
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
