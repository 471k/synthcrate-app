import { describe, it, expect, vi } from "vitest";
import { setUpServiceWorker, SW_DEV_RELOAD_KEY } from "@/app/serviceWorker";

/** A fake browser: a service-worker container, a cache store, a window and a session store. */
function fakeBrowser({ controlled = false, cacheKeys = ["synthcrate-shell-v5", "synthcrate-shell-v6", "someone-elses-cache"] } = {}) {
  const unregister = vi.fn(async () => true);
  const register = vi.fn(async () => ({}) as ServiceWorkerRegistration);
  const registrations = [{ unregister }, { unregister }] as unknown as ServiceWorkerRegistration[];
  const serviceWorker = {
    controller: controlled ? ({} as ServiceWorker) : null,
    register,
    getRegistrations: vi.fn(async () => registrations),
  };
  const nav = { serviceWorker } as unknown as Navigator;

  const keys = new Set(cacheKeys);
  const cacheStore = {
    keys: vi.fn(async () => [...keys]),
    delete: vi.fn(async (k: string) => keys.delete(k)),
  } as unknown as CacheStorage;

  const listeners: Record<string, (() => void)[]> = {};
  const reload = vi.fn();
  const win = {
    addEventListener: (type: string, fn: () => void) => { (listeners[type] ??= []).push(fn); },
    location: { reload },
  } as unknown as Window;

  const store = new Map<string, string>();
  const session = {
    getItem: (k: string) => store.get(k) ?? null,
    setItem: (k: string, v: string) => { store.set(k, v); },
  } as unknown as Storage;

  return { nav, cacheStore, win, session, keys, register, unregister, reload, listeners, serviceWorker, store };
}

describe("setUpServiceWorker (D24 DP1)", () => {
  it("registers /sw.js on load in a production build and unregisters nothing", async () => {
    const b = fakeBrowser();
    await setUpServiceWorker({ prod: true }, { nav: b.nav, caches: b.cacheStore, win: b.win, session: b.session });
    expect(b.register).not.toHaveBeenCalled();
    b.listeners.load?.forEach((fn) => fn());
    expect(b.register).toHaveBeenCalledWith("/sw.js");
    expect(b.unregister).not.toHaveBeenCalled();
    expect(b.keys.size).toBe(3);
  });

  it("in development unregisters every worker and deletes only this app's caches", async () => {
    const b = fakeBrowser();
    await setUpServiceWorker({ prod: false }, { nav: b.nav, caches: b.cacheStore, win: b.win, session: b.session });
    expect(b.unregister).toHaveBeenCalledTimes(2);
    expect([...b.keys]).toEqual(["someone-elses-cache"]);
    expect(b.register).not.toHaveBeenCalled();
    expect(b.reload).not.toHaveBeenCalled(); // no worker controlled the page
  });

  it("in development reloads once when a worker controlled the page, and not again in the same session", async () => {
    const b = fakeBrowser({ controlled: true });
    const deps = { nav: b.nav, caches: b.cacheStore, win: b.win, session: b.session };
    await setUpServiceWorker({ prod: false }, deps);
    expect(b.reload).toHaveBeenCalledTimes(1);
    expect(b.store.get(SW_DEV_RELOAD_KEY)).toBe("1");
    await setUpServiceWorker({ prod: false }, deps);
    expect(b.reload).toHaveBeenCalledTimes(1);
  });

  it("does nothing, and doesn't throw, where the browser has no service workers", async () => {
    const b = fakeBrowser();
    const nav = {} as Navigator;
    await expect(setUpServiceWorker({ prod: false }, { nav, caches: b.cacheStore, win: b.win, session: b.session })).resolves.toBeUndefined();
    await expect(setUpServiceWorker({ prod: true }, { nav, caches: b.cacheStore, win: b.win, session: b.session })).resolves.toBeUndefined();
    expect(b.keys.size).toBe(3);
    expect(b.listeners.load).toBeUndefined();
  });
});
