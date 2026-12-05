import { PUBLIC_PAGE_LOADERS } from "./publicPageLoaders";

/**
 * PD77 (a), Phi 2026-12-05: after the first page has loaded, while the browser is idle, fetch the public catalog
 * pages' chunks (home, Discover, charts, track, release and genre, creator) once, one at a time, so moving between
 * them doesn't wait for a download (route splitting, PW1, made those moves 250–390 ms slower on a throttled phone).
 *
 * Skipped entirely when the visitor asked to save data or is on a 2g connection, and when the first page isn't a
 * public catalog page (admin and creator pages never prefetch). A failed fetch is ignored: the route still loads on
 * demand, and a chunk missing after a deploy is handled there (PW2, chunkReload.ts).
 */

/** The fields of the Network Information API this reads; not every browser has `navigator.connection`. */
export interface ConnectionHint {
  saveData?: boolean;
  effectiveType?: string;
}

export interface PrefetchDeps {
  pathname: string;
  connection: ConnectionHint | undefined;
  loaders: ReadonlyArray<() => Promise<unknown>>;
  /** Runs the callback when the browser is idle (requestIdleCallback, or a 2 s timeout where it doesn't exist). */
  whenIdle: (run: () => void) => void;
}

const PUBLIC_CATALOG_PATH = /^\/(?:$|discover\/?$|charts\/|track\/|release\/|genre\/|artist\/)/;
const SLOW_CONNECTIONS = new Set(["slow-2g", "2g"]);

/** True when nothing should be prefetched: data saving or 2g, or a page that isn't a public catalog page. */
export function shouldSkipPrefetch(pathname: string, connection: ConnectionHint | undefined): boolean {
  if (connection?.saveData === true) return true;
  if (connection?.effectiveType !== undefined && SLOW_CONNECTIONS.has(connection.effectiveType)) return true;
  return !PUBLIC_CATALOG_PATH.test(pathname);
}

/** Schedules the prefetch; returns false when it was skipped. The loaders run one after another; failures are swallowed. */
export function prefetchPublicPages(deps: PrefetchDeps): boolean {
  if (shouldSkipPrefetch(deps.pathname, deps.connection)) return false;
  deps.whenIdle(() => {
    void (async () => {
      for (const load of deps.loaders) {
        try {
          await load();
        } catch {
          // Ignored on purpose: the route loads this chunk on demand if it's needed.
        }
      }
    })();
  });
  return true;
}

let installed = false;

/** Once per page load, after the window's load event, in production builds only (called from main.tsx). */
export function installPublicPagePrefetch(win: Window = window): void {
  if (installed) return;
  installed = true;
  const start = () => {
    const nav = win.navigator as Navigator & { connection?: ConnectionHint };
    prefetchPublicPages({
      pathname: win.location.pathname,
      connection: nav.connection,
      loaders: Object.values(PUBLIC_PAGE_LOADERS),
      whenIdle: (run) => {
        if (typeof win.requestIdleCallback === "function") win.requestIdleCallback(() => run());
        else win.setTimeout(run, 2000);
      },
    });
  };
  if (win.document.readyState === "complete") start();
  else win.addEventListener("load", start, { once: true });
}

/** For tests only: lets installPublicPagePrefetch run again. */
export function resetPublicPagePrefetchForTests(): void {
  installed = false;
}
