// PW2 (D43): after a deploy, a tab opened on the previous build asks for page chunks whose hashed names no longer
// exist, and Vite reports that as `vite:preloadError`. Reloading fetches the new index.html and its chunks. The
// guard reloads at most once per 10 s (a sessionStorage timestamp), so a chunk that is still missing after the
// reload shows the router's error instead of reloading forever; if storage is unavailable it doesn't reload at all.

export const CHUNK_RELOAD_KEY = "synthcrate:chunk-reload-at";
export const CHUNK_RELOAD_WINDOW_MS = 10_000;

export interface ChunkReloadDeps {
  storage: Pick<Storage, "getItem" | "setItem">;
  reload: () => void;
  now: () => number;
}

// Returns true when it reloaded. It cancels the event (so Vite doesn't rethrow) only then.
export function reloadOnceForMissingChunk(event: Event, deps: ChunkReloadDeps): boolean {
  try {
    const now = deps.now();
    const last = Number(deps.storage.getItem(CHUNK_RELOAD_KEY) ?? "0");
    if (now - last < CHUNK_RELOAD_WINDOW_MS) return false;
    deps.storage.setItem(CHUNK_RELOAD_KEY, String(now));
  } catch {
    return false;
  }
  event.preventDefault();
  deps.reload();
  return true;
}

export function installChunkReload(win: Window = window): void {
  win.addEventListener("vite:preloadError", (event) => {
    let storage: Storage;
    try {
      storage = win.sessionStorage;
    } catch {
      return;
    }
    reloadOnceForMissingChunk(event, { storage, reload: () => win.location.reload(), now: () => Date.now() });
  });
}
