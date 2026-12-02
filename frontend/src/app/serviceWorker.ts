/**
 * Service-worker setup (D24 DP1). The worker (`public/sw.js`) makes the production build an installable PWA with an
 * offline shell. It is registered in production builds only: the Vite dev server serves un-hashed module URLs
 * (`/src/**`, `/@vite/client`, `/node_modules/.vite/**`), and any worker that caches them pins a tab to whatever code it
 * loaded first. In development this module removes what an earlier build left behind instead: every registration for
 * this origin and every `synthcrate-shell-*` cache, then reloads once if a worker still controlled the page.
 */

/** Every cache `sw.js` creates starts with this; `sw.js` names it `synthcrate-shell-v<N>`. */
export const SW_CACHE_PREFIX = "synthcrate-shell-";

/** The `sessionStorage` key that limits the development cleanup to one reload per tab session. */
export const SW_DEV_RELOAD_KEY = "sc-sw-dev-cleanup";

export interface ServiceWorkerEnv {
  prod: boolean;
}

export interface ServiceWorkerDeps {
  nav?: Navigator;
  caches?: CacheStorage;
  win?: Window;
  session?: Storage;
}

/**
 * Production: registers `/sw.js` once the page has loaded, so it never competes with first paint.
 * Development: unregisters every worker, deletes this app's caches and reloads once when a worker controlled the page.
 * Does nothing where the browser has no service-worker support.
 */
export async function setUpServiceWorker(env: ServiceWorkerEnv, deps: ServiceWorkerDeps = {}): Promise<void> {
  const nav = deps.nav ?? (typeof navigator === "undefined" ? undefined : navigator);
  if (!nav || !("serviceWorker" in nav)) return;
  const win = deps.win ?? window;

  if (env.prod) {
    win.addEventListener("load", () => {
      nav.serviceWorker.register("/sw.js").catch((err: unknown) => {
        console.error("Service worker registration failed:", err);
      });
    });
    return;
  }

  const wasControlled = nav.serviceWorker.controller !== null;
  const registrations = await nav.serviceWorker.getRegistrations();
  await Promise.all(registrations.map((r) => r.unregister()));

  const cacheStorage = deps.caches ?? (typeof caches === "undefined" ? undefined : caches);
  if (cacheStorage) {
    const keys = await cacheStorage.keys();
    await Promise.all(keys.filter((k) => k.startsWith(SW_CACHE_PREFIX)).map((k) => cacheStorage.delete(k)));
  }

  const session = deps.session ?? win.sessionStorage;
  if (wasControlled && session.getItem(SW_DEV_RELOAD_KEY) === null) {
    session.setItem(SW_DEV_RELOAD_KEY, "1");
    win.location.reload();
  }
}
