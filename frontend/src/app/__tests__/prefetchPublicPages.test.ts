import { describe, it, expect, vi, afterEach } from "vitest";
import {
  installPublicPagePrefetch,
  prefetchPublicPages,
  resetPublicPagePrefetchForTests,
  shouldSkipPrefetch,
  type PrefetchDeps,
} from "../prefetchPublicPages";
import { PUBLIC_PAGE_LOADERS } from "../publicPageLoaders";

// PD77 (D45): the public catalog pages' chunks are fetched once, while idle, one at a time; never on save-data, 2g,
// or admin and creator pages; a failure is swallowed.

afterEach(() => {
  resetPublicPagePrefetchForTests();
  vi.useRealTimers();
});

function deps(overrides: Partial<PrefetchDeps> = {}): PrefetchDeps & { idle: Array<() => void> } {
  const idle: Array<() => void> = [];
  return { pathname: "/", connection: undefined, loaders: [], whenIdle: (run) => idle.push(run), idle, ...overrides };
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("shouldSkipPrefetch", () => {
  it.each(["/", "/discover", "/charts/top-100", "/track/night-drive", "/release/night-drive-ep", "/genre/techno", "/artist/ana"])(
    "prefetches from the public catalog page %s", (path) => {
      expect(shouldSkipPrefetch(path, undefined)).toBe(false);
    });

  it.each(["/platform", "/platform/moderation", "/creator/tracks", "/creator/tracks/t1", "/artists/a1", "/account/change-password", "/login", "/discoverx"])(
    "never prefetches from %s", (path) => {
      expect(shouldSkipPrefetch(path, undefined)).toBe(true);
    });

  it("skips when the visitor saves data or is on 2g", () => {
    expect(shouldSkipPrefetch("/", { saveData: true })).toBe(true);
    expect(shouldSkipPrefetch("/", { effectiveType: "slow-2g" })).toBe(true);
    expect(shouldSkipPrefetch("/", { effectiveType: "2g" })).toBe(true);
    expect(shouldSkipPrefetch("/", { effectiveType: "3g", saveData: false })).toBe(false);
    expect(shouldSkipPrefetch("/", { effectiveType: "4g" })).toBe(false);
  });
});

describe("prefetchPublicPages", () => {
  it("waits for idle time, then loads each chunk once, one at a time", async () => {
    const order: string[] = [];
    let releaseFirst: () => void = () => {};
    const first = vi.fn(() => new Promise<void>((resolve) => { order.push("first:start"); releaseFirst = () => { order.push("first:end"); resolve(); }; }));
    const second = vi.fn(async () => { order.push("second"); });
    const d = deps({ loaders: [first, second] });

    expect(prefetchPublicPages(d)).toBe(true);
    expect(first).not.toHaveBeenCalled();
    expect(d.idle).toHaveLength(1);

    d.idle[0]();
    await flush();
    expect(order).toEqual(["first:start"]);
    releaseFirst();
    await flush();
    expect(order).toEqual(["first:start", "first:end", "second"]);
    expect(first).toHaveBeenCalledTimes(1);
    expect(second).toHaveBeenCalledTimes(1);
  });

  it("swallows a failed chunk and goes on with the next", async () => {
    const failing = vi.fn(() => Promise.reject(new Error("chunk gone")));
    const next = vi.fn(async () => undefined);
    const d = deps({ loaders: [failing, next] });
    prefetchPublicPages(d);
    d.idle[0]();
    await flush();
    await flush();
    expect(failing).toHaveBeenCalledTimes(1);
    expect(next).toHaveBeenCalledTimes(1);
  });

  it("schedules nothing on save-data or an admin page", () => {
    const load = vi.fn(async () => undefined);
    const saveData = deps({ connection: { saveData: true }, loaders: [load] });
    expect(prefetchPublicPages(saveData)).toBe(false);
    const admin = deps({ pathname: "/platform", loaders: [load] });
    expect(prefetchPublicPages(admin)).toBe(false);
    expect(saveData.idle).toHaveLength(0);
    expect(admin.idle).toHaveLength(0);
    expect(load).not.toHaveBeenCalled();
  });
});

describe("installPublicPagePrefetch", () => {
  function fakeWindow(opts: { readyState: DocumentReadyState; idle: boolean; pathname?: string }) {
    const listeners: Record<string, () => void> = {};
    const win = {
      document: { readyState: opts.readyState },
      location: { pathname: opts.pathname ?? "/" },
      navigator: {},
      addEventListener: vi.fn((type: string, fn: () => void) => { listeners[type] = fn; }),
      setTimeout: vi.fn(),
      requestIdleCallback: opts.idle ? vi.fn() : undefined,
    };
    return { win: win as unknown as Window, raw: win, listeners };
  }

  it("waits for the load event, then asks for idle time (requestIdleCallback)", () => {
    const { win, raw, listeners } = fakeWindow({ readyState: "loading", idle: true });
    installPublicPagePrefetch(win);
    expect(raw.requestIdleCallback).not.toHaveBeenCalled();
    listeners.load();
    expect(raw.requestIdleCallback).toHaveBeenCalledTimes(1);
  });

  it("falls back to a 2 s timeout without requestIdleCallback, and installs only once", () => {
    const { win, raw } = fakeWindow({ readyState: "complete", idle: false });
    installPublicPagePrefetch(win);
    installPublicPagePrefetch(win);
    expect(raw.setTimeout).toHaveBeenCalledTimes(1);
    expect(raw.setTimeout.mock.calls[0][1]).toBe(2000);
  });

  it("does nothing on a creator page", () => {
    const { win, raw } = fakeWindow({ readyState: "complete", idle: true, pathname: "/creator/tracks" });
    installPublicPagePrefetch(win);
    expect(raw.requestIdleCallback).not.toHaveBeenCalled();
  });
});

describe("PUBLIC_PAGE_LOADERS", () => {
  it("covers the public catalog pages the routes use", async () => {
    expect(Object.keys(PUBLIC_PAGE_LOADERS).sort()).toEqual(["catalog", "charts", "creator", "discover", "home", "track"]);
    expect((await PUBLIC_PAGE_LOADERS.discover()).DiscoverPage).toBeTypeOf("function");
    expect((await PUBLIC_PAGE_LOADERS.catalog()).GenrePage).toBeTypeOf("function");
    expect((await PUBLIC_PAGE_LOADERS.catalog()).PublicReleasePage).toBeTypeOf("function");
  });
});
