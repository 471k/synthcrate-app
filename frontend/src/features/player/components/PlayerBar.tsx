import type { CSSProperties } from "react";
import { Link } from "react-router-dom";
import { Loader2, Pause, Play, SkipBack, SkipForward, Volume2, VolumeX, X } from "lucide-react";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { Button, buttonVariants } from "@/shared/components/ui/button";
import { CoverArt } from "@/shared/components/CoverArt";
import { cn } from "@/shared/utils/cn";
import { formatDuration } from "@/shared/utils/catalogFormat";
import { RowProvenance } from "@/features/tracks/components/catalog/RowProvenance";
import { muteToggled, retryRequested, selectCurrentTrack, selectPlayer, stopped, volumeChanged } from "../playerSlice";
import type { PlayerControls } from "./PlayerHost";

const ICON_BUTTON =
  "inline-flex h-11 w-11 shrink-0 items-center justify-center rounded-md text-foreground hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50";

/** Previous and next: round grey keys (D64). */
const KEY = cn(buttonVariants({ variant: "outline", size: "icon" }), "h-11 w-11 shrink-0 rounded-full");

/** The native range input (no new package, no slider primitive in the repo), as a channel with a key in it. */
const RANGE = "range-cut h-11 w-full rounded-md focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring";
/** How far the channel is lit, 0 to 1. A custom property set by script, which the CSP allows (a `style=""` attribute it doesn't). */
const lit = (fraction: number) => ({ "--range-fill": Math.min(1, Math.max(0, fraction)) }) as CSSProperties;

/**
 * The player bar (D60, spec §4.5): fixed to the bottom of the viewport, after the page in the tab order, never trapping
 * focus. One row from `page-md`; below it two rows (the track and its controls over the seek slider), and the volume
 * hides on touch screens, where the device's own volume applies. States: loading (`aria-busy`, a spinner on the play
 * button), error (a message and "Try again"), playing and paused. Not rendered while idle (`PlayerHost`).
 * D64: the bar is a plate; play is the green key, previous and next are grey ones, close and mute stay flat.
 */
export function PlayerBar({ controls }: { controls: PlayerControls }) {
  const dispatch = useAppDispatch();
  const track = useAppSelector(selectCurrentTrack);
  const status = useAppSelector((s) => selectPlayer(s)?.status ?? "idle");
  const positionMs = useAppSelector((s) => selectPlayer(s)?.positionMs ?? 0);
  const durationMs = useAppSelector((s) => selectPlayer(s)?.durationMs ?? null);
  const index = useAppSelector((s) => selectPlayer(s)?.index ?? 0);
  const count = useAppSelector((s) => selectPlayer(s)?.queue.length ?? 0);
  const volume = useAppSelector((s) => selectPlayer(s)?.volume ?? 1);
  const muted = useAppSelector((s) => selectPlayer(s)?.muted ?? false);
  if (!track) return null;

  const loading = status === "loading";
  const playing = status === "playing" || loading;
  const total = durationMs ?? 0;
  const position = Math.min(positionMs, total || positionMs);
  const timeText = `${formatDuration(position)} of ${formatDuration(total)}`;

  return (
    <section aria-label="Player" aria-busy={loading} data-testid="player-bar"
      className="fixed inset-x-0 bottom-0 z-[90] border-t border-rule bg-card text-foreground surface-plate">
      <div className="mx-auto grid max-w-screen-xl grid-cols-[minmax(0,1fr)_auto] items-center gap-x-2 px-3 py-1
        page-md:grid-cols-[minmax(0,18rem)_auto_minmax(0,1fr)_auto] page-md:gap-x-4">
        <div className="flex min-w-0 items-center gap-3">
          <CoverArt url={track.coverUrl} size="sm" placeholderKey={track.id} />
          <div className="min-w-0">
            <Link to={track.audition ? `/creator/tracks/${track.id}` : `/track/${track.slug}`}
              className="block truncate text-sm font-semibold hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring rounded-sm">
              {track.title}
            </Link>
            {track.creatorName && (
              <span className="block truncate text-xs text-muted-foreground">
                {track.creatorSlug
                  ? <Link to={`/artist/${track.creatorSlug}`}
                      className="rounded-sm hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
                      {track.creatorName}
                    </Link>
                  : track.creatorName}
              </span>
            )}
          </div>
          <RowProvenance title={track.title} slug={track.slug} generatorName={track.generatorName} vocalsMode={track.vocalsMode}
            aiClassification={track.aiClassification} partOrigins={track.partOrigins} />
        </div>

        <div className="flex items-center gap-1 page-md:gap-2">
          <button type="button" className={KEY} aria-label="Previous" onClick={controls.previous}>
            <SkipBack className="h-5 w-5" aria-hidden="true" />
          </button>
          <button type="button" aria-label={playing ? `Pause ${track.title}` : `Play ${track.title}`} aria-pressed={playing}
            onClick={status === "error" ? () => dispatch(retryRequested()) : controls.toggle}
            className={cn(buttonVariants({ variant: "default", size: "icon" }), "h-[46px] w-[46px] shrink-0 rounded-full")}>
            {loading
              ? <Loader2 className="h-5 w-5 motion-safe:animate-spin" aria-hidden="true" />
              : playing ? <Pause className="h-5 w-5" aria-hidden="true" /> : <Play className="h-5 w-5" aria-hidden="true" />}
          </button>
          <button type="button" className={KEY} aria-label="Next" onClick={controls.next} disabled={index >= count - 1}>
            <SkipForward className="h-5 w-5" aria-hidden="true" />
          </button>
          <button type="button" className={ICON_BUTTON} aria-label="Close player" onClick={() => dispatch(stopped())}>
            <X className="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div className="col-span-2 flex min-w-0 items-center gap-2 page-md:col-span-1">
          {status === "error" ? (
            <div className="flex flex-1 items-center justify-between gap-3">
              <p role="alert" className="text-sm text-destructive-text">Couldn't load this preview.</p>
              <Button variant="outline" className="min-h-11" onClick={() => dispatch(retryRequested())}>Try again</Button>
            </div>
          ) : (
            <>
              <span aria-hidden="true" className="w-10 shrink-0 text-right text-xs tabular-nums text-muted-foreground">
                {formatDuration(position)}
              </span>
              <input type="range" aria-label="Preview" min={0} max={Math.max(total, 1)} step={1000} value={position}
                aria-valuetext={timeText} disabled={total === 0} className={RANGE} style={lit(total > 0 ? position / total : 0)}
                onChange={(e) => controls.seek(Number(e.currentTarget.value))} />
              <span aria-hidden="true" className="w-10 shrink-0 text-xs tabular-nums text-muted-foreground">
                {formatDuration(total)}
              </span>
            </>
          )}
        </div>

        <div className="hidden items-center gap-1 page-md:flex [@media(hover:none)]:hidden">
          <div className="flex items-center gap-1">
            <button type="button" className={ICON_BUTTON} aria-label={muted ? "Unmute" : "Mute"} aria-pressed={muted}
              onClick={() => dispatch(muteToggled())}>
              {muted || volume === 0 ? <VolumeX className="h-5 w-5" aria-hidden="true" /> : <Volume2 className="h-5 w-5" aria-hidden="true" />}
            </button>
            <input type="range" aria-label="Volume" min={0} max={100} step={5} value={muted ? 0 : Math.round(volume * 100)}
              className={cn(RANGE, "w-24")} style={lit(muted ? 0 : volume)}
              onChange={(e) => dispatch(volumeChanged(Number(e.currentTarget.value) / 100))} />
          </div>
        </div>
      </div>
    </section>
  );
}
