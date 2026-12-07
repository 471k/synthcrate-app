import { Loader2, Mail } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { GoogleSignInButton } from "@/shared/components/GoogleSignInButton";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  useIssueReauthNonceMutation,
  useRequestAccountActionLinkMutation,
  type AccountAction,
  type SignInMethod,
} from "../accountApi";
import { isTooManyAttempts, serverMessage } from "../accountProof";

interface PasswordlessProofStepProps {
  action: AccountAction;
  /** How the account signs in (GET account/me). Google is offered unless the account is known to be Apple-only. */
  signInMethods: SignInMethod[];
  /** Called with the ID token Google returns after the re-sign-in. */
  onGoogleToken: (idToken: string) => void;
  /** Why the last confirmation was refused, when there was one. */
  error?: string | null;
}

export const LINK_SENT_MESSAGE = "Check your inbox: the link works for 30 minutes.";
const TOO_MANY_REQUESTS = "Too many requests. Wait a minute, then try again.";

/**
 * D51 (AS3, AS4, AS8): how an account without a password confirms it's the owner before an account action. Two ways:
 * sign in to Google again (the server ties that sign-in to this action with a nonce), or open a single-use link we
 * email to the account's address. Nothing is fetched until the person chooses one.
 */
export function PasswordlessProofStep({ action, signInMethods, onGoogleToken, error }: PasswordlessProofStepProps) {
  const [issueNonce, nonceState] = useIssueReauthNonceMutation();
  const [requestLink, linkState] = useRequestAccountActionLinkMutation();

  // An account known to sign in with Apple only has no Google account to confirm with. An account whose method
  // isn't recorded yet (created before sign-in methods were stored) may still be a Google one.
  const offersGoogle = signInMethods.includes("google") || signInMethods.length === 0;
  const nonce = nonceState.data?.nonce;

  const nonceError = nonceState.error
    ? isTooManyAttempts(nonceState.error)
      ? TOO_MANY_REQUESTS
      : "Google confirmation couldn't start. Try again, or use the email link."
    : null;
  const linkError = linkState.error
    ? isTooManyAttempts(linkState.error)
      ? (serverMessage(linkState.error) ?? TOO_MANY_REQUESTS)
      : "We couldn't send the link. Try again."
    : null;

  return (
    <section aria-labelledby="confirm-its-you" className="space-y-4">
      <div className="space-y-1">
        <h2 id="confirm-its-you" className="text-sm font-semibold">
          First, confirm it's you
        </h2>
        <p className="text-sm text-muted-foreground">
          {offersGoogle
            ? "Your account has no password, so confirm with Google or with a link we email you."
            : "Your account has no password, so confirm with a link we email you."}
        </p>
      </div>

      {error && (
        <p className="text-sm text-destructive-text" role="alert">
          {error}
        </p>
      )}

      {offersGoogle && (
        <div className="space-y-2">
          {nonce ? (
            <>
              <p className="text-sm text-muted-foreground">Continue with the Google account you use for SynthCrate.</p>
              <GoogleSignInButton key={nonce} nonce={nonce} onCredential={onGoogleToken} />
            </>
          ) : (
            <Button
              type="button"
              className="w-full min-h-11"
              disabled={nonceState.isLoading}
              onClick={() => void issueNonce(action)}
            >
              {nonceState.isLoading ? (
                <Loader2 className="h-4 w-4 animate-spin mr-2 motion-reduce:animate-none" aria-hidden="true" />
              ) : null}
              Confirm with Google
            </Button>
          )}
          {nonceError && (
            <p className="text-sm text-destructive-text" role="alert">
              {nonceError}
            </p>
          )}
        </div>
      )}

      <div className="space-y-2">
        <Button
          type="button"
          variant="outline"
          className="w-full min-h-11"
          disabled={linkState.isLoading}
          onClick={() => void requestLink(action)}
        >
          {linkState.isLoading ? (
            <Loader2 className="h-4 w-4 animate-spin mr-2 motion-reduce:animate-none" aria-hidden="true" />
          ) : (
            <Mail className="h-4 w-4 mr-2" aria-hidden="true" />
          )}
          {linkState.isSuccess ? "Send another link" : offersGoogle ? "Email me a link instead" : "Email me a link"}
        </Button>
        {linkState.isSuccess && (
          <p className="text-sm" role="status">
            {LINK_SENT_MESSAGE} Open it in this browser, signed in to this account.
          </p>
        )}
        {linkError && (
          <p className="text-sm text-destructive-text" role="alert">
            {linkError}
          </p>
        )}
      </div>

      <LiveAnnouncement
        message={nonceState.isLoading ? "Starting Google confirmation" : linkState.isLoading ? "Sending the link" : ""}
      />
    </section>
  );
}
