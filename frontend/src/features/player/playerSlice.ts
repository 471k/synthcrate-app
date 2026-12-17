import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import type { RootState } from "@/app/store";
import type { QueueTrack } from "./player.types";

/**
 * The persistent player (D60, PD86, spec §4.4). One slice, one `<audio>` element (`PlayerHost`). `status` is what the
 * listener asked for and what the element reports:
 * - `idle`: nothing chosen; the bar is not rendered.
 * - `loading`: a play was asked for and the clip is not playing yet (link on its way, buffering, next track).
 * - `playing` / `paused`: what the element reports.
 * - `error`: the link or the audio failed (the bar shows "Couldn't load this preview." and a retry).
 * Playback only ever starts from a listener's action (WCAG 1.4.2): nothing here plays on load. The logout reset in
 * `store.ts` clears it.
 */
export type PlayerStatus = "idle" | "loading" | "playing" | "paused" | "error";

export interface PlayerState {
  status: PlayerStatus;
  queue: QueueTrack[];
  index: number;
  /** The clip's place in the track and its length, once the link has come (null before). */
  startMs: number | null;
  durationMs: number | null;
  trackDurationMs: number | null;
  /** Position inside the clip. */
  positionMs: number;
  volume: number;
  muted: boolean;
  source: "web";
  /** `Preview:Enabled` is false (the API said PREVIEWS_OFF): no play control renders for the rest of the session. */
  previewsOff: boolean;
  /** Tracks whose preview answered 404 (taken down or removed since the list loaded): their control hides. */
  unavailable: Record<string, true>;
  /**
   * Part of the preview query's argument: every start, retry and re-resolve asks for a fresh link (a new cache entry),
   * so a link is never reused past its 5 minutes and a failed answer is never served from the cache.
   */
  attempt: number;
  /** The current track's link expired mid-play and was asked for again once (spec §4.4); a second failure is an error. */
  reResolved: boolean;
  /** P4: a new play session for every track started (not a resume or a re-resolve): one `startPlay` per session. */
  session: number;
}

export const initialPlayerState: PlayerState = {
  status: "idle",
  queue: [],
  index: 0,
  startMs: null,
  durationMs: null,
  trackDurationMs: null,
  positionMs: 0,
  volume: 1,
  muted: false,
  source: "web",
  previewsOff: false,
  unavailable: {},
  attempt: 0,
  reResolved: false,
  session: 0,
};

function startTrack(state: PlayerState, index: number) {
  state.index = index;
  state.status = "loading";
  state.positionMs = 0;
  state.startMs = null;
  state.durationMs = null;
  state.trackDurationMs = null;
  state.attempt += 1;
  state.reResolved = false;
  state.session += 1;
}

function stop(state: PlayerState) {
  state.status = "idle";
  state.queue = [];
  state.index = 0;
  state.positionMs = 0;
  state.startMs = null;
  state.durationMs = null;
  state.trackDurationMs = null;
}

const playerSlice = createSlice({
  name: "player",
  initialState: initialPlayerState,
  reducers: {
    /** A listener pressed play on a track: the queue becomes the list it was in, starting at that track. */
    playRequested: (state, { payload }: PayloadAction<{ queue: QueueTrack[]; index: number }>) => {
      const queue = payload.queue.filter((t, i) => i === payload.index || !state.unavailable[t.id]);
      const track = payload.queue[payload.index];
      if (!track) return;
      state.queue = queue;
      startTrack(state, queue.indexOf(track));
    },
    /** Resume the current track (play after a pause). */
    resumed: (state) => {
      if (state.queue.length === 0) return;
      if (state.status === "paused" || state.status === "error") state.status = "loading";
    },
    previewResolved: (state, { payload }: PayloadAction<{ trackId: string; startMs: number; durationMs: number; trackDurationMs: number | null }>) => {
      if (state.queue[state.index]?.id !== payload.trackId) return;
      state.startMs = payload.startMs;
      state.durationMs = payload.durationMs;
      state.trackDurationMs = payload.trackDurationMs;
    },
    /**
     * The preview answered 404. With `off` (the kill switch) every control hides and the player stops; otherwise only
     * this track's control hides, and the player moves on to the next track or stops. Silent: no error copy (spec §4.5).
     */
    previewUnavailable: (state, { payload }: PayloadAction<{ trackId: string; off: boolean }>) => {
      if (payload.off) {
        state.previewsOff = true;
        stop(state);
        return;
      }
      state.unavailable[payload.trackId] = true;
      if (state.queue[state.index]?.id !== payload.trackId) return;
      const rest = state.queue.filter((t) => t.id !== payload.trackId);
      if (state.index < rest.length) {
        state.queue = rest;
        startTrack(state, state.index);
      } else {
        stop(state);
      }
    },
    playbackStarted: (state) => {
      if (state.queue.length > 0) state.status = "playing";
    },
    paused: (state) => {
      if (state.status === "playing" || state.status === "loading") state.status = "paused";
    },
    /** The clip played to its end: the next track in the list, or stop at the end of the list (no loop). */
    ended: (state) => {
      if (state.index < state.queue.length - 1) {
        startTrack(state, state.index + 1);
      } else {
        state.status = "paused";
        state.positionMs = 0;
      }
    },
    failed: (state) => {
      if (state.queue.length > 0) state.status = "error";
    },
    retryRequested: (state) => {
      if (state.status !== "error") return;
      state.status = "loading";
      state.attempt += 1;
      state.reResolved = false;
    },
    /** The link ran out (5 minutes) while the track was playing or paused: ask once for a new one and resume. */
    linkExpired: (state) => {
      if (state.queue.length === 0 || state.reResolved) return;
      state.status = "loading";
      state.attempt += 1;
      state.reResolved = true;
    },
    positionChanged: (state, { payload }: PayloadAction<number>) => {
      state.positionMs = Math.max(0, payload);
    },
    next: (state) => {
      if (state.index < state.queue.length - 1) startTrack(state, state.index + 1);
    },
    previous: (state) => {
      if (state.index > 0) startTrack(state, state.index - 1);
    },
    volumeChanged: (state, { payload }: PayloadAction<number>) => {
      state.volume = Math.min(1, Math.max(0, payload));
      if (state.volume > 0) state.muted = false;
    },
    muteToggled: (state) => {
      state.muted = !state.muted;
    },
    /** The listener closed the bar. */
    stopped: (state) => {
      stop(state);
    },
  },
});

export const {
  playRequested, resumed, previewResolved, previewUnavailable, playbackStarted, paused, ended, failed, retryRequested,
  linkExpired, positionChanged, next, previous, volumeChanged, muteToggled, stopped,
} = playerSlice.actions;

export default playerSlice.reducer;

/**
 * The slice, or undefined in a store built without it (component tests that build a small store): every reader treats
 * that as idle, so a `TrackRow` renders the same with or without the player.
 */
export const selectPlayer = (s: RootState): PlayerState | undefined => (s as Partial<RootState>).player;
export const selectCurrentTrack = (s: RootState): QueueTrack | null => {
  const p = selectPlayer(s);
  return p && p.status !== "idle" ? p.queue[p.index] ?? null : null;
};
/** Whether a play control should render for a track that has a preview. */
export const selectCanPlay = (s: RootState, trackId: string): boolean => {
  const p = selectPlayer(s);
  return !p || (!p.previewsOff && !p.unavailable[trackId]);
};
/** The player's status for one track: its own status when it is the current track, else idle. */
export const selectTrackStatus = (s: RootState, trackId: string): PlayerStatus => {
  const p = selectPlayer(s);
  if (!p || p.status === "idle") return "idle";
  return p.queue[p.index]?.id === trackId ? p.status : "idle";
};
