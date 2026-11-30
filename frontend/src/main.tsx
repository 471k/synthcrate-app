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
import "./index.css";

// Local dev auto sign-in (2026-11-29): a dev server started with VITE_DEV_AUTO_SIGNIN=true (the run skill's start.sh)
// opens signed in as a seeded demo account, with a switcher for the role. `import.meta.env.DEV` is false in every
// production build, so Vite drops both dynamic imports and none of it ships. See src/dev/devAutoSignIn.ts.
const DEV_AUTO_SIGNIN = import.meta.env.DEV && import.meta.env.VITE_DEV_AUTO_SIGNIN === "true";
const DevRoleSwitcher = DEV_AUTO_SIGNIN ? lazy(() => import("./dev/DevRoleSwitcher")) : null;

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
          {/* UX7: one After Hours scope for every SPA page. */}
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

// Installable PWA (backlog item 7) — registered after the initial render so it never blocks
// first paint. Caches only the static app shell (see sw.js); never intercepts /api/ or /hubs/.
if ("serviceWorker" in navigator) {
  window.addEventListener("load", () => {
    navigator.serviceWorker.register("/sw.js").catch((err) => {
      console.error("Service worker registration failed:", err);
    });
  });
}
