import { describe, it, expect, vi, beforeEach } from "vitest";
import { readFileSync } from "node:fs";
import { runInNewContext } from "node:vm";

/**
 * Runs the real `public/sw.js` in a sandbox with a fake `self`, `caches` and `fetch`, and checks which requests it
 * answers from the cache, which it sends to the network first, and which it leaves alone (D24 DP2). It runs in the
 * default jsdom environment: the shared setup file needs `window`, and Node's own `Response` is still available.
 */
const ORIGIN = "https://synthcrate.test";
const SOURCE = readFileSync("public/sw.js", "utf8");

interface FakeRequest { url: string; method: string; mode: string }
interface FetchEvent { request: FakeRequest; respondWith: (r: Promise<Response>) => void }
interface LifecycleEvent { waitUntil: (p: Promise<unknown>) => void }

function keyOf(r: FakeRequest | string): string {
  return typeof r === "string" ? new URL(r, ORIGIN).href : r.url;
}

function loadWorker(stored: Record<string, string> = {}, existingCaches: string[] = []) {
  const entries = new Map<string, Response>(Object.entries(stored).map(([path, body]) => [`${ORIGIN}${path}`, new Response(body)]));
  const cacheNames = new Set(existingCaches);
  const cache = {
    put: vi.fn(async (r: FakeRequest, res: Response) => { entries.set(keyOf(r), res); }),
    addAll: vi.fn(async () => undefined),
  };
  const caches = {
    match: vi.fn(async (r: FakeRequest | string) => entries.get(keyOf(r))?.clone()),
    open: vi.fn(async (name: string) => { cacheNames.add(name); return cache; }),
    keys: vi.fn(async () => [...cacheNames]),
    delete: vi.fn(async (name: string) => cacheNames.delete(name)),
  };
  const fetchMock = vi.fn(async (r: FakeRequest) => new Response(`network ${new URL(r.url).pathname}`));
  const listeners: Record<string, (e: unknown) => void> = {};
  const self = {
    location: { origin: ORIGIN },
    addEventListener: (type: string, fn: (e: unknown) => void) => { listeners[type] = fn; },
    skipWaiting: vi.fn(),
    clients: { claim: vi.fn() },
  };
  runInNewContext(SOURCE, { self, caches, fetch: fetchMock, Response, URL, Promise, console });

  /** Dispatches a fetch event; resolves to the response, or to null when the worker didn't call respondWith. */
  async function request(path: string, init: { method?: string; mode?: string } = {}): Promise<Response | null> {
    let responded: Promise<Response> | null = null;
    const url = path.startsWith("http") ? path : `${ORIGIN}${path}`;
    const event: FetchEvent = {
      request: { url, method: init.method ?? "GET", mode: init.mode ?? "no-cors" },
      respondWith: (r) => { responded = r; },
    };
    listeners.fetch(event);
    return responded === null ? null : await responded;
  }

  async function activate(): Promise<void> {
    let done: Promise<unknown> = Promise.resolve();
    const event: LifecycleEvent = { waitUntil: (p) => { done = p; } };
    listeners.activate(event);
    await done;
  }

  return { request, activate, fetchMock, cacheNames, entries };
}

describe("sw.js routing (D24 DP2)", () => {
  beforeEach(() => vi.restoreAllMocks());

  it("serves a hashed /assets/ file from the cache without touching the network", async () => {
    const w = loadWorker({ "/assets/index-abc.js": "cached js" });
    const res = await w.request("/assets/index-abc.js");
    expect(await res?.text()).toBe("cached js");
    expect(w.fetchMock).not.toHaveBeenCalled();
  });

  it("fetches an uncached /assets/ file and keeps a copy", async () => {
    const w = loadWorker();
    const res = await w.request("/assets/index-new.css");
    expect(await res?.text()).toBe("network /assets/index-new.css");
    await vi.waitFor(() => expect(w.entries.has(`${ORIGIN}/assets/index-new.css`)).toBe(true));
  });

  it.each(["/src/main.tsx", "/fonts/dm-sans-400.woff2", "/icons/icon-192.png", "/og-image.png"])(
    "goes to the network first for the un-hashed %s, even with a cached copy",
    async (path) => {
      const w = loadWorker({ [path]: "stale copy" });
      const res = await w.request(path);
      expect(w.fetchMock).toHaveBeenCalledTimes(1);
      expect(await res?.text()).toBe(`network ${path}`);
    },
  );

  it.each(["/src/main.tsx", "/fonts/dm-sans-400.woff2", "/icons/icon-192.png", "/og-image.png"])(
    "falls back to the cached %s when the network is down",
    async (path) => {
      const w = loadWorker({ [path]: "offline copy" });
      w.fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
      const res = await w.request(path);
      expect(await res?.text()).toBe("offline copy");
    },
  );

  it("answers with a network error, never undefined, when offline and nothing is cached", async () => {
    const w = loadWorker();
    w.fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    const res = await w.request("/fonts/missing.woff2");
    expect(res?.type).toBe("error");
  });

  it("falls back to the cached root shell for an offline navigation", async () => {
    const w = loadWorker({ "/": "<html>shell</html>" });
    w.fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    const res = await w.request("/track/some-slug", { mode: "navigate" });
    expect(await res?.text()).toBe("<html>shell</html>");
  });

  it.each([
    ["an API call", "/api/v1/tracks", {}],
    ["the SignalR hub", "/hubs/x", {}],
    ["a POST", "/assets/index-abc.js", { method: "POST" }],
    ["a cross-origin request", "https://cdn.example.com/cover.jpg", {}],
  ])("leaves %s alone", async (_label, path, init) => {
    const w = loadWorker({ "/assets/index-abc.js": "cached js" });
    expect(await w.request(path, init)).toBeNull();
    expect(w.fetchMock).not.toHaveBeenCalled();
  });

  it("deletes the v5 cache when it activates", async () => {
    const w = loadWorker({}, ["synthcrate-shell-v5", "synthcrate-shell-v6"]);
    await w.activate();
    expect([...w.cacheNames]).toEqual(["synthcrate-shell-v6"]);
  });
});
