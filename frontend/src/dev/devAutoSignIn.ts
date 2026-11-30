// Local dev auto sign-in (2026-11-29). Loaded only from main.tsx behind `import.meta.env.DEV` and
// VITE_DEV_AUTO_SIGNIN=true, so a production build contains none of this (Vite replaces DEV with false and the
// dynamic import is dropped). The API side, POST /api/v1/dev/sign-in, is mapped only in its Development environment
// with DevAuth:Enabled, and signs in as the seeded demo account of a role with ordinary tokens.
import { logout, setCredentials } from "@/features/auth/authSlice";
import { decodeToken } from "@/shared/utils/jwt";
import type { AppDispatch, RootState } from "@/app/store";

// Only what this module touches, so a test can pass a store with just the auth slice.
interface Store {
  dispatch: AppDispatch | ((action: ReturnType<typeof logout> | ReturnType<typeof setCredentials>) => unknown);
  getState: () => Pick<RootState, "auth">;
}

export const DEV_MODE_KEY = "dev-sign-in-mode";
export const DEV_ROLES = ["listener", "creator", "admin"] as const;
export type DevMode = (typeof DEV_ROLES)[number] | "signed-out";
export const DEFAULT_DEV_MODE: DevMode = "creator";

function isDevMode(value: string | null): value is DevMode {
  return value === "signed-out" || (DEV_ROLES as readonly string[]).includes(value ?? "");
}

export function readDevMode(): DevMode {
  const stored = localStorage.getItem(DEV_MODE_KEY);
  return isDevMode(stored) ? stored : DEFAULT_DEV_MODE;
}

/**
 * Signs in as the demo account of the chosen role when there is no session yet. An existing session (a manual
 * sign-in, or the last auto sign-in) is kept, so this never fights a sign-in made by hand. Failure leaves the app
 * signed out and says why in the console; it never blocks the app from rendering.
 */
export async function devAutoSignIn(store: Store, fetchImpl: typeof fetch = fetch): Promise<void> {
  const mode = readDevMode();
  if (mode === "signed-out" || store.getState().auth.token) return;

  try {
    const response = await fetchImpl("/api/v1/dev/sign-in", {
      method:  "POST",
      headers: { "Content-Type": "application/json" },
      body:    JSON.stringify({ role: mode }),
    });
    if (!response.ok) {
      console.warn(
        `Dev sign-in failed (HTTP ${response.status}). Start the API with the run skill's start.sh ` +
        "(Development, DevAuth:Enabled and Seeding:Enabled).",
      );
      return;
    }
    const { accessToken, refreshToken } = (await response.json()) as { accessToken: string; refreshToken: string };
    store.dispatch(setCredentials({ ...decodeToken(accessToken), refreshToken }));
  } catch {
    console.warn("Dev sign-in failed: the API is not reachable.");
  }
}

/** Remembers the mode, ends the current session and reloads, so the next load signs in as the new role. */
export function switchDevMode(store: Store, mode: DevMode, reload: () => void = () => window.location.reload()): void {
  localStorage.setItem(DEV_MODE_KEY, mode);
  store.dispatch(logout());
  reload();
}
