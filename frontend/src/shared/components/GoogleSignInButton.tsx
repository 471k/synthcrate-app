import { useEffect, useRef, useState } from "react";
import { loadGoogleIdentity } from "@/shared/utils/loadGoogleIdentity";

interface GoogleSignInButtonProps {
  onCredential: (credential: string) => void;
  disabled?: boolean;
  /**
   * D51 (AS3): a nonce from the server, sent to Google and returned inside the ID token, so the token confirms one
   * account action for the signed-in user and nothing else. Sign-in and sign-up pass none.
   */
  nonce?: string;
}

const RENDER_CHECK_DELAY_MS = 2500;

/**
 * Renders Google's own "Sign in with Google" button.
 * Required for the built-in popup fallback: Google's button tries FedCM/One Tap
 * first, then opens a real login popup when the browser has no active Google
 * session. A custom-styled button driven by google.accounts.id.prompt() alone
 * cannot do this — prompt() silently no-ops if there's no existing session.
 *
 * renderButton() has no success/failure callback — if the button iframe fails
 * (e.g. a misconfigured or not-yet-propagated OAuth client origin), it leaves
 * the container empty with no visible sign that anything went wrong. We check
 * for a rendered iframe shortly after and surface a fallback message instead
 * of silently showing nothing.
 *
 * CE3 (D21): the button loads Google's script itself (`loadGoogleIdentity`, once per page), so pages without the button
 * never load it. A failed load shows the same fallback message.
 */
export function GoogleSignInButton({ onCredential, disabled = false, nonce }: GoogleSignInButtonProps) {
  const containerRef = useRef<HTMLDivElement>(null);
  const [status, setStatus] = useState<"loading" | "ready" | "failed">("loading");

  // Keep the latest callback in a ref rather than the effect's dependency array — callers
  // rarely memoize inline handlers, and re-running the effect on every new function identity
  // calls google.accounts.id.initialize() again, which logs "called multiple times ... only
  // the last initialized instance will be used" and can drop in-flight sign-in attempts.
  const onCredentialRef = useRef(onCredential);
  useEffect(() => {
    onCredentialRef.current = onCredential;
  }, [onCredential]);

  useEffect(() => {
    let cancelled = false;
    let checkTimer: number | undefined;

    function render() {
      const container = containerRef.current;
      const gsi = window.google?.accounts?.id;
      if (cancelled) return;
      if (!gsi || !container) {
        setStatus("failed");
        return;
      }

      gsi.initialize({
        client_id:             import.meta.env.VITE_GOOGLE_CLIENT_ID as string,
        callback:              ({ credential }) => onCredentialRef.current(credential),
        auto_select:           false,
        cancel_on_tap_outside: true,
        ...(nonce ? { nonce } : {}),
      });

      const width = Math.min(container.clientWidth || 300, 400);
      gsi.renderButton(container, {
        type:  "standard",
        theme: "filled_black",
        size:  "large",
        text:  "continue_with",
        shape: "rectangular",
        width,
      });

      checkTimer = window.setTimeout(() => {
        const iframe = container.querySelector("iframe");
        const rendered = iframe !== null && iframe.clientWidth > 0 && iframe.clientHeight > 0;
        setStatus(rendered ? "ready" : "failed");
      }, RENDER_CHECK_DELAY_MS);
    }

    loadGoogleIdentity().then(render, () => { if (!cancelled) setStatus("failed"); });

    return () => {
      cancelled = true;
      window.clearTimeout(checkTimer);
    };
    // Sign-in passes no nonce, so this still runs once there. A new nonce (a new confirmation attempt) starts Google again with it.
  }, [nonce]);

  return (
    <div>
      <div
        ref={containerRef}
        data-testid="google-signin-button"
        className={[
          "flex w-full justify-center",
          disabled ? "pointer-events-none opacity-50" : "",
          status === "failed" ? "hidden" : "",
        ].filter(Boolean).join(" ")}
      />
      {status === "failed" && (
        <p className="text-xs text-destructive-text text-center" role="alert">
          Google Sign-In is unavailable right now. Please try again later or sign in with email.
        </p>
      )}
    </div>
  );
}
