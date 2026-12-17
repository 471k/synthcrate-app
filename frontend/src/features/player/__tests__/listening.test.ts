import { describe, expect, it } from "vitest";
import { addListening, MAX_TICK_SECONDS, newSession, resetBaseline, shouldComplete } from "../listening";

function play(s: ReturnType<typeof newSession>, from: number, to: number, step = 0.25) {
  for (let t = from + step; t <= to + 1e-9; t += step) addListening(s, t, false);
}

describe("listening", () => {
  it("counts only time actually played, in ms", () => {
    const s = newSession(1, "t1");
    resetBaseline(s, 0);
    play(s, 0, 10);
    expect(Math.round(s.listenedMs)).toBe(10000);
  });

  it("scrubbing adds nothing: a seek, a jump past the tick limit and a step back", () => {
    const s = newSession(1, "t1");
    resetBaseline(s, 0);
    play(s, 0, 5);
    addListening(s, 80, true); // the slider moved: the element is seeking
    addListening(s, 80.25, false);
    expect(Math.round(s.listenedMs)).toBe(5250);
    addListening(s, 80.25 + MAX_TICK_SECONDS + 1, false); // a jump without a seeking flag
    expect(Math.round(s.listenedMs)).toBe(5250);
    addListening(s, 10, false); // backwards
    expect(Math.round(s.listenedMs)).toBe(5250);
  });

  it("a pause adds nothing, and the same session (one token) carries on after it", () => {
    const s = newSession(1, "t1");
    s.token = "tok";
    resetBaseline(s, 0);
    play(s, 0, 20);
    // paused for a minute: no ticks; resumed at the same position
    resetBaseline(s, 20);
    play(s, 20, 30);
    expect(Math.round(s.listenedMs)).toBe(30000);
    expect(s.token).toBe("tok");
  });

  it("completes once, only with a token and only after the minimum", () => {
    const s = newSession(1, "t1");
    resetBaseline(s, 0);
    play(s, 0, 31);
    expect(shouldComplete(s, 30000)).toBe(false);
    s.token = "tok";
    expect(shouldComplete(s, 30000)).toBe(true);
    s.completed = true;
    expect(shouldComplete(s, 30000)).toBe(false);
  });

  it("each session has its own client event id", () => {
    expect(newSession(1, "t1").clientEventId).not.toBe(newSession(2, "t1").clientEventId);
    expect(newSession(1, "t1").clientEventId).toMatch(/^[0-9a-f-]{36}$/);
  });
});
