import { Loader2, Pause, Play } from "lucide-react";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { buttonVariants } from "@/shared/components/ui/button";
import { cn } from "@/shared/utils/cn";
import { paused, playRequested, resumed, retryRequested, selectCanPlay, selectTrackStatus } from "../playerSlice";
import type { QueueTrack } from "../player.types";

/** Over a cover: there when the cover is pointed at or the button has the focus, and always on a touch screen. */
const ON_HOVER = "opacity-0 group-hover:opacity-100 focus-visible:opacity-100 [@media(hover:none)]:opacity-100";
const ICON_SIZE = { overlay: "h-4 w-4", corner: "h-5 w-5", standalone: "h-5 w-5", round: "h-5 w-5", dome: "h-9 w-9" } as const;

/**
 * A track's play control (D60, spec §4.5). Pressing it plays the track's preview, with `queue` (the list it is in) as
 * what "next" and "previous" walk through; pressing it again pauses. Its name is "Play {title} by {creator}" or
 * "Pause {title}", and `aria-pressed` says whether it is playing. It renders nothing when previews are off or the track's
 * preview has gone (no disabled button, no apology copy); a caller renders it only for a track with a preview.
 *
 * `overlay`: over a row's 40 px cover, a 44 px target, shown on hover and keyboard focus, always on touch screens and
 * while its track is the current one. Only a 28 px disc behind the icon is dark (D69, PP1), so the cover stays visible. In
 * a list under 17rem wide the row has no cover, and it looks and sits like `standalone`. `corner`: the same over a crate's
 * large cover, where a dark 44 px square hides little. `standalone`: a visible button (the track page, the creator's
 * audition, a row with no cover). `round` (D64): a grey 44 px key at the end of a row on a plate. `dome` (D64): the first screen's and the track
 * page's 92 px green key, set in a channel, with a ring of light around it that turns by the record's rule (PD163).
 */
export function PlayButton({ track, queue, index, variant, className, tourId }: {
  track: QueueTrack;
  /** The list the track is in, in order; defaults to the track alone. */
  queue?: QueueTrack[];
  /** The track's place in `queue`. */
  index?: number;
  variant: "overlay" | "corner" | "standalone" | "round" | "dome";
  className?: string;
  tourId?: string;
}) {
  const dispatch = useAppDispatch();
  const canPlay = useAppSelector((s) => selectCanPlay(s, track.id));
  const status = useAppSelector((s) => selectTrackStatus(s, track.id));
  if (!canPlay) return null;

  const loading = status === "loading";
  const playing = status === "playing" || loading;
  const label = playing
    ? `Pause ${track.title}`
    : `Play ${track.title}${track.creatorName ? ` by ${track.creatorName}` : ""}`;

  const onClick = () => {
    if (playing) dispatch(paused());
    else if (status === "paused") dispatch(resumed());
    else if (status === "error") dispatch(retryRequested());
    else {
      const list = queue && index !== undefined && queue[index]?.id === track.id ? queue : [track];
      dispatch(playRequested({ queue: list, index: list === queue ? index ?? 0 : 0 }));
    }
  };

  const Icon = loading ? Loader2 : playing ? Pause : Play;
  const plain =
    "relative z-10 inline-flex h-11 w-11 shrink-0 items-center justify-center rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";
  const shape: Record<typeof variant, string> = {
    overlay: cn(plain, "group/play absolute -left-0.5 -top-0.5 text-foreground",
      "@max-[17rem]:static @max-[17rem]:border @max-[17rem]:border-input @max-[17rem]:bg-background @max-[17rem]:opacity-100",
      status === "idle" && ON_HOVER),
    corner: cn(plain, "absolute bg-background/80 text-foreground hover:bg-background", status === "idle" && ON_HOVER),
    standalone: cn(plain, "border border-input bg-background text-foreground hover:bg-accent hover:text-accent-foreground"),
    round: cn(buttonVariants({ variant: "outline", size: "icon" }), "relative z-10 h-11 w-11 shrink-0 rounded-full"),
    dome: cn(buttonVariants({ variant: "default", size: "icon" }), "relative h-[92px] w-[92px] shrink-0 rounded-full"),
  };
  const icon = <Icon className={cn(ICON_SIZE[variant], loading && "motion-safe:animate-spin")} aria-hidden="true" />;
  const button = (
    <button type="button" aria-label={label} aria-pressed={playing} aria-busy={loading || undefined}
      data-tour={tourId} data-testid="play-button" onClick={onClick} className={cn(shape[variant], variant !== "dome" && className)}>
      {variant === "overlay" ? (
        <span data-testid="play-disc"
          className="flex h-7 w-7 items-center justify-center rounded-full bg-background/80 group-hover/play:bg-background">
          {icon}
        </span>
      ) : icon}
    </button>
  );
  if (variant !== "dome") return button;
  return (
    <span className={cn("surface-well relative inline-flex shrink-0 rounded-full p-[9px]", className)}>
      {/* 38 px outside the key. */}
      <span aria-hidden="true" data-testid="dome-flare" data-playing={status === "playing"}
        className="flare absolute -inset-[29px] [--flare-turn:11s] [mask-image:radial-gradient(closest-side,transparent_52%,#000_60%,transparent_100%)]" />
      {button}
    </span>
  );
}
