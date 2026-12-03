/**
 * CE3 (D21): Google Identity Services, loaded only where the Google button is shown. It used to load from index.html on
 * every page, and the script injects an inline <style> wherever it runs, a CSP violation on pages that never sign in.
 * One shared promise: two buttons (or a remount) append the script once. A failed load is forgotten, so the next mount
 * can try again.
 */
export const GSI_SRC = "https://accounts.google.com/gsi/client";

let pending: Promise<void> | null = null;

function gsiReady(): boolean {
  return Boolean(window.google?.accounts?.id);
}

export function loadGoogleIdentity(): Promise<void> {
  if (gsiReady()) return Promise.resolve();
  if (pending) return pending;
  pending = new Promise<void>((resolve, reject) => {
    const script = document.createElement("script");
    script.src = GSI_SRC;
    script.async = true;
    script.onload = () => (gsiReady() ? resolve() : reject(new Error("Google Identity Services loaded without its API")));
    script.onerror = () => reject(new Error("Google Identity Services failed to load"));
    document.head.appendChild(script);
  }).catch((error: unknown) => {
    pending = null;
    document.head.querySelectorAll(`script[src="${GSI_SRC}"]`).forEach((s) => s.remove());
    throw error;
  });
  return pending;
}

/** Tests only: forget the shared promise. */
export function resetGoogleIdentityLoader(): void {
  pending = null;
}
