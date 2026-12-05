import { describe, it, expect, vi } from "vitest";
import { CHUNK_RELOAD_KEY, CHUNK_RELOAD_WINDOW_MS, installChunkReload, reloadOnceForMissingChunk } from "../chunkReload";

function memoryStorage(initial: Record<string, string> = {}) {
  const data = new Map(Object.entries(initial));
  return { getItem: (k: string) => data.get(k) ?? null, setItem: (k: string, v: string) => void data.set(k, v), data };
}

const preloadError = () => new Event("vite:preloadError", { cancelable: true });

describe("reloadOnceForMissingChunk (PW2)", () => {
  it("reloads, records the time and cancels the event the first time", () => {
    const storage = memoryStorage();
    const reload = vi.fn();
    const event = preloadError();
    expect(reloadOnceForMissingChunk(event, { storage, reload, now: () => 50_000 })).toBe(true);
    expect(reload).toHaveBeenCalledTimes(1);
    expect(event.defaultPrevented).toBe(true);
    expect(storage.data.get(CHUNK_RELOAD_KEY)).toBe("50000");
  });

  it("doesn't reload a second time within 10 s, and lets the error through", () => {
    const storage = memoryStorage();
    const reload = vi.fn();
    reloadOnceForMissingChunk(preloadError(), { storage, reload, now: () => 50_000 });
    const second = preloadError();
    expect(reloadOnceForMissingChunk(second, { storage, reload, now: () => 50_000 + CHUNK_RELOAD_WINDOW_MS - 1 })).toBe(false);
    expect(reload).toHaveBeenCalledTimes(1);
    expect(second.defaultPrevented).toBe(false);
  });

  it("reloads again once 10 s have passed", () => {
    const storage = memoryStorage({ [CHUNK_RELOAD_KEY]: "50000" });
    const reload = vi.fn();
    expect(reloadOnceForMissingChunk(preloadError(), { storage, reload, now: () => 50_000 + CHUNK_RELOAD_WINDOW_MS })).toBe(true);
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it("doesn't reload when storage throws (it couldn't stop a loop)", () => {
    const reload = vi.fn();
    const event = preloadError();
    const storage = { getItem: () => { throw new Error("blocked"); }, setItem: () => undefined };
    expect(reloadOnceForMissingChunk(event, { storage, reload, now: () => 1 })).toBe(false);
    expect(reload).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });

  it("doesn't reload when writing the timestamp throws", () => {
    const reload = vi.fn();
    const storage = { getItem: () => null, setItem: () => { throw new Error("quota"); } };
    expect(reloadOnceForMissingChunk(preloadError(), { storage, reload, now: () => 1 })).toBe(false);
    expect(reload).not.toHaveBeenCalled();
  });
});

describe("installChunkReload", () => {
  it("listens for vite:preloadError on the window and reloads through location", () => {
    const target = new EventTarget();
    const reload = vi.fn();
    const storage = memoryStorage();
    const win = Object.assign(target, { sessionStorage: storage, location: { reload } }) as unknown as Window;
    installChunkReload(win);
    const event = preloadError();
    win.dispatchEvent(event);
    expect(reload).toHaveBeenCalledTimes(1);
    expect(event.defaultPrevented).toBe(true);
    win.dispatchEvent(preloadError());
    expect(reload).toHaveBeenCalledTimes(1);
  });

  it("does nothing when sessionStorage can't be read", () => {
    const target = new EventTarget();
    const reload = vi.fn();
    const win = Object.defineProperty(Object.assign(target, { location: { reload } }), "sessionStorage", {
      get: () => { throw new Error("SecurityError"); },
    }) as unknown as Window;
    installChunkReload(win);
    const event = preloadError();
    win.dispatchEvent(event);
    expect(reload).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });
});
