// CE1 (D21): first, so Zod is jitless before any module that defines or parses a schema runs.
import "./app/zodConfig";
import { StrictMode, Suspense, lazy } from "react";
import { createRoot } from "react-dom/client";
import { Provider } from "react-redux";
import { RouterProvider } from "react-router-dom";
import { Toaster } from "./shared/components/ui/sonner";
import { ErrorBoundary } from "./shared/components/ErrorBoundary";
import { CookieConsentBanner } from "./shared/components/CookieConsentBanner";
import { StagingBanner } from "./shared/components/StagingBanner";
import { AppThemeScope } from "./shared/components/AppThemeScope";
import { TrafficBeacon } from "./shared/hooks/useTrafficBeacon";
import { store } from "./app/store";
import { router } from "./app/router";
import { setUpServiceWorker } from "./app/serviceWorker";
import { installChunkReload } from "./app/chunkReload";
import { installPublicPagePrefetch } from "./app/prefetchPublicPages";
import "./index.css";

// Local dev auto sign-in (2026-11-29): a dev server started with VITE_DEV_AUTO_SIGNIN=true (the run skill's start.sh)
// opens signed in as a seeded demo account, with a switcher for the role. `import.meta.env.DEV` is false in every
// production build, so Vite drops both dynamic imports and none of it ships. See src/dev/devAutoSignIn.ts.
const DEV_AUTO_SIGNIN = import.meta.env.DEV && import.meta.env.VITE_DEV_AUTO_SIGNIN === "true";
const DevRoleSwitcher = DEV_AUTO_SIGNIN ? lazy(() => import("./dev/DevRoleSwitcher")) : null;

// PW2 (D43): a page chunk missing after a deploy reloads the tab once (app/chunkReload.ts).
installChunkReload();

async function start() {
  // Before the first render, so route guards never see the signed-out moment and redirect to /login.
  if (DEV_AUTO_SIGNIN) {
    const { devAutoSignIn } = await import("./dev/devAutoSignIn");
    await devAutoSignIn(store);
  }

  createRoot(document.getElementById("root")!).render(
    <StrictMode>
      <ErrorBoundary>
        <Provider store={store}>
          {/* The canvas box around every SPA page; the palette itself is on :root (D63). */}
          <AppThemeScope>
            <StagingBanner />
            <RouterProvider router={router} />
            <Toaster />
            <CookieConsentBanner />
            <TrafficBeacon />
            {DevRoleSwitcher && <Suspense fallback={null}><DevRoleSwitcher /></Suspense>}
          </AppThemeScope>
        </Provider>
      </ErrorBoundary>
    </StrictMode>
  );
}

void start();

// Installable PWA, in production builds only (D24 DP1): registered on load so it never blocks first paint. The dev
// server's module URLs aren't content-hashed, so a worker there served a tab whatever code it cached first; in
// development this call instead removes any worker and cache an earlier build left behind. See app/serviceWorker.ts
// and public/sw.js.
void setUpServiceWorker({ prod: import.meta.env.PROD });

// PD77 (D45): once the first page has loaded, the public catalog pages' chunks are fetched while the browser is idle
// (skipped on save-data, 2g, and admin or creator pages). Production builds only: the dev server has no chunks.
if (import.meta.env.PROD) installPublicPagePrefetch();
