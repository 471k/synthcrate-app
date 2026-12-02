// Hand-rolled, Cache-API-based service worker — no Workbox (a new dependency, even as a CDN
// script this app has no precedent of loading a third-party runtime script). Registered in
// production builds only (src/app/serviceWorker.ts, D24 DP1). Bump CACHE_NAME on ANY change
// to this file: the byte change makes browsers install the new worker, and its `activate`
// deletes every older cache, so returning visitors never keep a stale shell.
const CACHE_NAME = "synthcrate-shell-v6";
const SHELL_ASSETS = ["/", "/manifest.json"];

self.addEventListener("install", (event) => {
  event.waitUntil(
    caches.open(CACHE_NAME).then((cache) => cache.addAll(SHELL_ASSETS))
  );
  self.skipWaiting();
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    caches.keys().then((keys) =>
      Promise.all(keys.filter((k) => k !== CACHE_NAME).map((k) => caches.delete(k)))
    )
  );
  self.clients.claim();
});

// Stores a copy of a successful response; never blocks the response itself.
function remember(request, response) {
  if (response.ok) {
    const clone = response.clone();
    caches.open(CACHE_NAME).then((cache) => cache.put(request, clone));
  }
  return response;
}

self.addEventListener("fetch", (event) => {
  const url = new URL(event.request.url);

  // Never intercept cross-origin requests (R2 cover and profile images, Google sign-in, ...):
  // this cache only ever has same-origin files to serve, and re-issuing a cross-origin fetch
  // from the worker's own context is unnecessary and, in Playwright's harness, breaks
  // route-level mocking of that request (the mock never sees a request that comes from the
  // worker rather than the page).
  if (url.origin !== self.location.origin) {
    return;
  }

  // Never intercept API calls or the SignalR hub: always hit the network. API data is per-user
  // and changes constantly; a stale catalog or account response is worse than an error.
  if (url.pathname.startsWith("/api/") || url.pathname.startsWith("/hubs/")) {
    return;
  }

  // Cache API only supports GET; caching a POST/PUT/etc. throws "Request method is unsupported".
  // Let every non-GET request (form posts, analytics beacons, ...) go straight to the network.
  if (event.request.method !== "GET") {
    return;
  }

  // Network-first for the HTML shell itself (page navigations + manifest.json): the shell
  // changes on every deploy (its <script> tags point at the CURRENT build's content-hashed
  // JS/CSS), so caching it cache-first would pin a returning visitor to the build they first
  // loaded (a real bug in the template this app came from, 2026-09-17). Falls back to the
  // cached shell only when the network is unavailable (offline).
  const isNavigation = event.request.mode === "navigate";
  const isShellRequest = isNavigation || url.pathname === "/manifest.json";
  if (isShellRequest) {
    event.respondWith(
      fetch(event.request)
        .then((response) => remember(event.request, response))
        .catch(() =>
          // A navigation's own URL (e.g. "/track/some-slug") is never cached individually:
          // only "/" and "/manifest.json" are precached, and respondWith(undefined) throws.
          // React Router re-derives the page from the URL once the cached root shell loads,
          // so "/" is the right fallback for every navigation.
          (isNavigation ? caches.match("/") : caches.match(event.request)).then(
            (cached) => cached || Response.error()
          )
        )
    );
    return;
  }

  // Cache-first ONLY for Vite's build output under /assets/: those filenames are
  // content-hashed (nginx serves them `immutable`), so the same URL always means the same
  // bytes and a cached copy can never go stale.
  if (url.pathname.startsWith("/assets/")) {
    event.respondWith(
      caches.match(event.request).then(
        (cached) => cached || fetch(event.request).then((response) => remember(event.request, response))
      )
    );
    return;
  }

  // Everything else keeps its URL across deploys (public/ files such as /fonts/*, /icons/*,
  // /og-image.png and the user manual; in a dev server, every un-hashed module), so it goes
  // network-first, with the cached copy only as the offline fallback (D24 DP2).
  event.respondWith(
    fetch(event.request)
      .then((response) => remember(event.request, response))
      .catch(() => caches.match(event.request).then((cached) => cached || Response.error()))
  );
});
