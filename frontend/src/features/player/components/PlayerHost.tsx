import { lazy, Suspense, useEffect, useRef } from "react";
import { skipToken } from "@reduxjs/toolkit/query";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  ended, failed, linkExpired, next, paused, playbackStarted, positionChanged, previous, resumed, selectCurrentTrack,
  selectPlayer,
} from "../playerSlice";
import { useGetCreatorTrackPreviewQuery, useGetTrackPreviewQuery } from "../previewApi";
import { useCompletePlayMutation, useStartPlayMutation } from "@/features/plays/playsApi";
import { addListening, newSession, resetBaseline, shouldComplete, type ListeningSession } from "../listening";
import type { QueueTrack } from "../player.types";

// The bar loads only once something plays, so the entry chunk carries the host, not the bar (D60, entry budget).
const PlayerBar = lazy(() => import("./PlayerBar").then((m) => ({ default: m.PlayerBar })));

/** What the bar can ask the element to do. */
export interface PlayerControls {
  toggle: () => void;
  seek: (ms: number) => void;
  previous: () => void;
  next: () => void;
}

/** "Previous" restarts the clip after its first 3 seconds, as most players do, and goes back a track before that. */
const RESTART_AFTER_MS = 3000;

function setMediaSession(session: MediaSession, track: QueueTrack, el: HTMLAudioElement, actions: {
  play: () => void; pause: () => void; previous: () => void; next: () => void;
}) {
  if (typeof MediaMetadata !== "undefined") {
    session.metadata = new MediaMetadata({
      title: track.title,
      artist: track.creatorName ?? "",
      artwork: track.coverUrl ? [{ src: track.coverUrl }] : [],
    });
  }
  const handlers: [MediaSessionAction, MediaSessionActionHandler][] = [
    ["play", actions.play],
    ["pause", actions.pause],
    ["previoustrack", actions.previous],
    ["nexttrack", actions.next],
    ["seekto", (d) => { if (d.seekTime != null) el.currentTime = d.seekTime; }],
  ];
  for (const [action, handler] of handlers) {
    try { session.setActionHandler(action, handler); } catch { /* an action this browser doesn't support */ }
  }
}

function clearMediaSession(session: MediaSession) {
  session.metadata = null;
  for (const action of ["play", "pause", "previoustrack", "nexttrack", "seekto"] as MediaSessionAction[]) {
    try { session.setActionHandler(action, null); } catch { /* not supported */ }
  }
}

/**
 * The persistent player (D60, PD86, spec §4.4): mounted once in `AppRoot`, above every role layout, so its one
 * `<audio>` element and its bar survive every route change. The preview link comes from RTK Query (public, or the
 * creator's own for an audition); nothing here fetches in an effect.
 *
 * **The approved effect** (`docs/claude/conventions.md`, "Approved useEffect exceptions"): one `useEffect` keeps the
 * element in step with the slice (src, play, pause, volume, mute) and the Media Session with the current track. That is
 * device synchronisation, not data fetching. The element's events go back to the slice through its props.
 *
 * Never autoplays: the element has no source until a listener presses play, and a refused `play()` (a browser's
 * autoplay rule) leaves the player paused.
 */
export function PlayerHost() {
  const dispatch = useAppDispatch();
  const audioRef = useRef<HTMLAudioElement>(null);
  /** Where to resume after an expired link is replaced (seconds into the clip). Written only in event handlers. */
  const resumeAtRef = useRef<number | null>(null);
  /** P4: the current play session's counting (token, measured time). Written only in event handlers. */
  const listenRef = useRef<ListeningSession | null>(null);
  const [startPlay] = useStartPlayMutation();
  const [completePlay] = useCompletePlayMutation();

  const current = useAppSelector(selectCurrentTrack);
  const status = useAppSelector((s) => selectPlayer(s)?.status ?? "idle");
  const attempt = useAppSelector((s) => selectPlayer(s)?.attempt ?? 0);
  const volume = useAppSelector((s) => selectPlayer(s)?.volume ?? 1);
  const muted = useAppSelector((s) => selectPlayer(s)?.muted ?? false);
  const index = useAppSelector((s) => selectPlayer(s)?.index ?? 0);
  const reResolved = useAppSelector((s) => selectPlayer(s)?.reResolved ?? false);
  const session = useAppSelector((s) => selectPlayer(s)?.session ?? 0);

  const publicPreview = useGetTrackPreviewQuery(
    current && !current.audition ? { trackId: current.id, slug: current.slug, attempt } : skipToken);
  const creatorPreview = useGetCreatorTrackPreviewQuery(current?.audition ? { trackId: current.id, attempt } : skipToken);
  // currentData: the answer for this track and attempt only, never the previous track's link while the next one loads.
  const preview = current?.audition ? creatorPreview.currentData : publicPreview.currentData;
  const url = preview?.url ?? null;
  const wantPlay = status === "loading" || status === "playing";

  const controls: PlayerControls = {
    toggle: () => {
      dispatch(status === "playing" || status === "loading" ? paused() : resumed());
    },
    seek: (ms) => {
      const el = audioRef.current;
      if (el) el.currentTime = ms / 1000;
      dispatch(positionChanged(ms));
    },
    previous: () => {
      const positionMs = (audioRef.current?.currentTime ?? 0) * 1000;
      if (index === 0 || positionMs > RESTART_AFTER_MS) controls.seek(0);
      else dispatch(previous());
    },
    next: () => { dispatch(next()); },
  };

  // Approved exception (see above): device synchronisation only.
  useEffect(() => {
    const el = audioRef.current;
    if (!el) return;
    const session = typeof navigator !== "undefined" && "mediaSession" in navigator ? navigator.mediaSession : null;
    if (!current) {
      if (el.getAttribute("src")) {
        el.pause();
        el.removeAttribute("src");
        el.load();
      }
      if (session) clearMediaSession(session);
      return;
    }
    el.volume = volume;
    el.muted = muted;
    if (session) {
      setMediaSession(session, current, el, {
        play: () => { dispatch(resumed()); },
        pause: () => { dispatch(paused()); },
        previous: () => { dispatch(previous()); },
        next: () => { dispatch(next()); },
      });
    }
    if (!url) {
      el.pause();
      return;
    }
    if (el.getAttribute("src") !== url) el.setAttribute("src", url);
    if (wantPlay) {
      Promise.resolve(el.play()).catch((e: unknown) => {
        // A browser that refuses playback (autoplay rules) leaves the player paused; an aborted load (the next track
        // replaced this one) is not a failure.
        if (e instanceof DOMException && e.name === "NotAllowedError") dispatch(paused());
      });
    } else {
      el.pause();
    }
  }, [current, url, wantPlay, volume, muted, dispatch]);

  const onError = () => {
    const el = audioRef.current;
    if (!el || !current || !el.getAttribute("src")) return;
    const expired = preview ? Date.parse(preview.expiresAt) <= Date.now() : false;
    if (expired && !reResolved) {
      resumeAtRef.current = el.currentTime;
      dispatch(linkExpired());
    } else {
      dispatch(failed());
    }
  };

  // P4 (spec §4.6): count the play through the one qualified-play pipeline. Errors are ignored on purpose: while counting
  // is off (404, 503) or rate limited (429), playback must carry on as if nothing happened. An audition never counts.
  const onPlaying = (el: HTMLAudioElement) => {
    dispatch(playbackStarted());
    if (!current || current.audition) return;
    let s = listenRef.current;
    if (!s || s.session !== session) {
      s = newSession(session, current.id);
      listenRef.current = s;
    }
    resetBaseline(s, el.currentTime);
    if (!s.started) {
      s.started = true;
      const counting = s;
      startPlay({ trackId: current.id, source: "Web" }).unwrap()
        .then((r) => { counting.token = typeof r.playToken === "string" && r.playToken ? r.playToken : null; })
        .catch(() => { /* counting off or refused: silent */ });
    }
  };

  const onTick = (el: HTMLAudioElement) => {
    dispatch(positionChanged(Math.round(el.currentTime * 1000)));
    const s = listenRef.current;
    if (!s || s.session !== session || status !== "playing") return;
    addListening(s, el.currentTime, el.seeking);
    if (preview && shouldComplete(s, preview.minListenMs)) {
      s.completed = true;
      completePlay({ playToken: s.token!, listenedMs: Math.round(s.listenedMs), clientEventId: s.clientEventId }).unwrap()
        .catch(() => { /* counting off or refused: silent */ });
    }
  };

  const announcement = current
    ? `Preview: ${current.title}${current.creatorName ? ` by ${current.creatorName}` : ""}`
    : "";

  return (
    <>
      {current && <div aria-hidden="true" data-testid="player-spacer" className="h-36 page-md:h-20" />}
      <audio
        ref={audioRef}
        preload="auto"
        data-testid="player-audio"
        className="hidden"
        onPlaying={(e) => onPlaying(e.currentTarget)}
        onPause={() => {
          // Only a pause the listener or the system caused; switching tracks pauses the element on the way (status loading).
          if (status === "playing") dispatch(paused());
        }}
        onEnded={() => dispatch(ended())}
        onTimeUpdate={(e) => onTick(e.currentTarget)}
        onSeeking={(e) => { if (listenRef.current) resetBaseline(listenRef.current, e.currentTarget.currentTime); }}
        onLoadedMetadata={(e) => {
          if (resumeAtRef.current != null) {
            e.currentTarget.currentTime = resumeAtRef.current;
            resumeAtRef.current = null;
          }
        }}
        onError={onError}
      />
      <LiveAnnouncement message={announcement} />
      {current && (
        <Suspense fallback={null}>
          <PlayerBar controls={controls} />
        </Suspense>
      )}
    </>
  );
}
