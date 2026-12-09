import { extractErrorMessage } from "./extractErrorMessage";

/** Shown for network errors, 5xx and anything else the server didn't explain. */
export const OAUTH_FALLBACK_MESSAGE = "Sign-in failed. Please try again.";

/**
 * D53 (A3): what a refused Google or Apple sign-in or sign-up says. A 422 carries the server's own sentence (D51-C1,
 * D51-C2: "We couldn't sign you in with that account…", "You already have an account. Sign in instead.", "No account
 * found…"), shown as written. Network errors, 5xx and other statuses keep the fixed sentence. A plain Error (the Apple
 * popup's own failures) keeps its message, as before.
 */
export function oauthErrorMessage(err: unknown): string {
  if (err && typeof err === "object" && "status" in err) {
    return err.status === 422 ? extractErrorMessage(err, OAUTH_FALLBACK_MESSAGE) : OAUTH_FALLBACK_MESSAGE;
  }
  return err instanceof Error ? err.message : OAUTH_FALLBACK_MESSAGE;
}
