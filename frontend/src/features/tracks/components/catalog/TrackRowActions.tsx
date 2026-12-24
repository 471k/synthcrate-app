import { useRef, useState } from "react";
import { MoreHorizontal } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/shared/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/shared/components/ui/dropdown-menu";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { formatDuration, formatReleaseDate } from "@/shared/utils/catalogFormat";
import { cn } from "@/shared/utils/cn";
import type { AiClassification } from "@/features/tracks/tracks.types";
import { CLASSIFICATION_LABELS } from "@/features/tracks/provenanceParts";
import { ReportDialog } from "@/features/moderation/components/ReportDialog";

export interface TrackRowActionsTrack {
  id: string;
  title: string;
  slug: string;
  genreName?: string | null;
  publishedAt?: string | null;
  durationMs?: number | null;
  generatorName?: string | null;
  aiClassification?: AiClassification | null;
}

/**
 * A track row's overflow menu (D24 DP7): "Share…" (only where the browser can share), "Copy link" and "Report…". No
 * play, queue or price item: those wait for previews and a player (ui-reference §13, which also places the future play
 * overlay on the row's cover). Where the row hides its genre, date and length columns (below `page-lg`, or always in a
 * compact row), the menu starts with them. D64: `sayHowMade` puts how the track was made before them, below `page-md`,
 * where a row on a plate has no room for the button that says it.
 */
export function TrackRowActions({ track, infoBlock, sayHowMade = false }: {
  track: TrackRowActionsTrack;
  /** "narrow" shows the info block below page-lg only; "always" in compact rows; "never" hides it. */
  infoBlock: "narrow" | "always" | "never";
  sayHowMade?: boolean;
}) {
  const [reportOpen, setReportOpen] = useState(false);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const url = `${SITE_URL}/track/${track.slug}`;
  const canShare = typeof navigator !== "undefined" && typeof navigator.share === "function";
  const info = [
    track.genreName ? `Genre: ${track.genreName}` : null,
    track.publishedAt ? `Released ${formatReleaseDate(track.publishedAt)}` : null,
    track.durationMs != null ? `Length ${formatDuration(track.durationMs)}` : null,
  ].filter((line): line is string => line !== null);
  const made = sayHowMade ? [
    track.aiClassification ? CLASSIFICATION_LABELS[track.aiClassification] : null,
    track.generatorName ? `Made with ${track.generatorName}` : null,
  ].filter((line): line is string => line !== null) : [];
  const showInfo = infoBlock !== "never" && info.length + made.length > 0;

  async function share() {
    try {
      await navigator.share({ title: track.title, url });
    } catch (err) {
      if (err instanceof DOMException && err.name === "AbortError") return; // the person closed the share sheet
      toast.error("Couldn't share the track");
    }
  }

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(url);
      toast.success("Link copied");
    } catch {
      toast.error("Couldn't copy the link");
    }
  }

  return (
    <>
      {/* modal={false}: the menu opens a dialog; a modal menu closing under an opening dialog can leave the page inert. */}
      <DropdownMenu modal={false}>
        <DropdownMenuTrigger asChild>
          <Button
            ref={triggerRef}
            variant="ghost"
            size="icon"
            aria-label={`More actions for ${track.title}`}
            className="relative z-10 h-11 w-11 shrink-0 text-muted-foreground"
          >
            <MoreHorizontal className="h-4 w-4" aria-hidden="true" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="w-56">
          {showInfo && (
            <div className={cn(infoBlock === "narrow" && "page-lg:hidden", info.length === 0 && "page-md:hidden")}>
              <DropdownMenuLabel className="space-y-0.5 text-xs font-normal text-muted-foreground">
                {made.map((line) => <span key={line} className="block page-md:hidden">{line}</span>)}
                {info.map((line) => <span key={line} className="block">{line}</span>)}
              </DropdownMenuLabel>
              <DropdownMenuSeparator />
            </div>
          )}
          {canShare && <DropdownMenuItem className="min-h-11" onSelect={() => void share()}>Share…</DropdownMenuItem>}
          <DropdownMenuItem className="min-h-11" onSelect={() => void copyLink()}>Copy link</DropdownMenuItem>
          <DropdownMenuSeparator />
          <DropdownMenuItem className="min-h-11" onSelect={() => setReportOpen(true)}>Report…</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
      {/* Mounted only while open: a list of 50 rows shouldn't hold 50 report forms. Closing unmounts it, and focus goes
          back to this row's menu button. */}
      {reportOpen && (
        <ReportDialog
          targetType="Track"
          targetId={track.id}
          targetTitle={track.title}
          showTrigger={false}
          open
          onOpenChange={setReportOpen}
          onCloseAutoFocus={(e) => { e.preventDefault(); triggerRef.current?.focus(); }}
        />
      )}
    </>
  );
}
