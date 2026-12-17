import { describe, expect, it } from "vitest";
import reducer, {
  ended, failed, initialPlayerState, linkExpired, next, paused, playbackStarted, playRequested, positionChanged, previewResolved,
  previewUnavailable, previous, resumed, retryRequested, stopped, volumeChanged, type PlayerState,
} from "../playerSlice";
import type { QueueTrack } from "../player.types";
import { store } from "@/app/store";
import { logout } from "@/features/auth/authSlice";

const t = (id: string): QueueTrack => ({
  id, slug: `s-${id}`, title: `Track ${id}`, creatorName: "Ana", creatorSlug: "ana", coverUrl: null, generatorName: "Suno",
});
const QUEUE = [t("a"), t("b"), t("c")];

function run(...actions: Parameters<typeof reducer>[1][]): PlayerState {
  return actions.reduce<PlayerState>((s, a) => reducer(s, a), initialPlayerState);
}

describe("playerSlice", () => {
  it("starts idle: nothing plays until a listener asks", () => {
    expect(reducer(undefined, { type: "@@init" })).toEqual(initialPlayerState);
    expect(initialPlayerState.status).toBe("idle");
  });

  it("play → loading, the element playing → playing, pause → paused, resume → loading", () => {
    let s = run(playRequested({ queue: QUEUE, index: 1 }));
    expect(s.status).toBe("loading");
    expect(s.queue[s.index].id).toBe("b");
    s = reducer(s, playbackStarted());
    expect(s.status).toBe("playing");
    s = reducer(s, paused());
    expect(s.status).toBe("paused");
    s = reducer(s, resumed());
    expect(s.status).toBe("loading");
  });

  it("each start asks for a fresh link (attempt), and resume keeps the same one", () => {
    const s1 = run(playRequested({ queue: QUEUE, index: 0 }));
    const s2 = reducer(reducer(s1, playbackStarted()), paused());
    expect(reducer(s2, resumed()).attempt).toBe(s1.attempt);
    expect(reducer(s1, next()).attempt).toBe(s1.attempt + 1);
  });

  it("records the clip window for the current track only", () => {
    let s = run(playRequested({ queue: QUEUE, index: 0 }));
    s = reducer(s, previewResolved({ trackId: "b", startMs: 1, durationMs: 2, trackDurationMs: 3 }));
    expect(s.durationMs).toBeNull();
    s = reducer(s, previewResolved({ trackId: "a", startMs: 40000, durationMs: 120000, trackDurationMs: 200000 }));
    expect([s.startMs, s.durationMs, s.trackDurationMs]).toEqual([40000, 120000, 200000]);
  });

  it("next and previous walk the queue; ended goes on, and the end of the list stops (no loop)", () => {
    let s = run(playRequested({ queue: QUEUE, index: 0 }), playbackStarted());
    s = reducer(s, next());
    expect(s.index).toBe(1);
    s = reducer(s, previous());
    expect(s.index).toBe(0);
    s = reducer(s, previous());
    expect(s.index).toBe(0);
    s = reducer(reducer(s, ended()), ended());
    expect(s.index).toBe(2);
    s = reducer(reducer(s, playbackStarted()), positionChanged(119000));
    s = reducer(s, ended());
    expect(s.status).toBe("paused");
    expect(s.index).toBe(2);
    expect(s.positionMs).toBe(0);
  });

  it("a failed link or audio is an error; retry asks again", () => {
    let s = run(playRequested({ queue: QUEUE, index: 0 }), failed());
    expect(s.status).toBe("error");
    const before = s.attempt;
    s = reducer(s, retryRequested());
    expect(s.status).toBe("loading");
    expect(s.attempt).toBe(before + 1);
  });

  it("an expired link is asked for again once only", () => {
    let s = run(playRequested({ queue: QUEUE, index: 0 }), playbackStarted(), linkExpired());
    expect(s.status).toBe("loading");
    expect(s.reResolved).toBe(true);
    const attempt = s.attempt;
    s = reducer(s, linkExpired());
    expect(s.attempt).toBe(attempt);
  });

  it("a 404 hides that track's control and moves on; the end of the list stops", () => {
    let s = run(playRequested({ queue: QUEUE, index: 1 }), previewUnavailable({ trackId: "b", off: false }));
    expect(s.unavailable.b).toBe(true);
    expect(s.queue.map((q) => q.id)).toEqual(["a", "c"]);
    expect(s.queue[s.index].id).toBe("c");
    expect(s.status).toBe("loading");
    s = reducer(s, previewUnavailable({ trackId: "c", off: false }));
    expect(s.status).toBe("idle");
  });

  it("the kill switch (PREVIEWS_OFF) stops the player and hides every control", () => {
    const s = run(playRequested({ queue: QUEUE, index: 0 }), previewUnavailable({ trackId: "a", off: true }));
    expect(s.previewsOff).toBe(true);
    expect(s.status).toBe("idle");
    expect(s.queue).toEqual([]);
  });

  it("volume stays between 0 and 1, and close stops", () => {
    expect(run(volumeChanged(3)).volume).toBe(1);
    expect(run(volumeChanged(-1)).volume).toBe(0);
    expect(run(playRequested({ queue: QUEUE, index: 0 }), stopped()).status).toBe("idle");
  });

  it("logout clears the player (the store's reset)", () => {
    store.dispatch(playRequested({ queue: QUEUE, index: 0 }));
    expect(store.getState().player.status).toBe("loading");
    store.dispatch(logout());
    expect(store.getState().player).toEqual(initialPlayerState);
  });
});
