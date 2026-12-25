import { Loader2 } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Button } from "@/shared/components/ui/button";
import { emailInIdToken } from "@/shared/utils/jwt";
import { oauthErrorMessage } from "@/shared/utils/oauthErrorMessage";
import type { OAuthToken } from "../useOAuthSignIn";
import { SignUpTerms } from "./SignUpTerms";

const PROVIDER = { google: "Google", apple: "Apple" } as const;

interface CreateAccountQuestionProps {
  token: OAuthToken;
  onCreate: () => Promise<unknown>;
  onCancel: () => void;
}

/**
 * D68 (SE13): the sign-in page asks before it creates an account, so nobody who used another address last time ends up
 * with a second account by accident. The address is read from the token the page holds, only to be shown here.
 */
export function CreateAccountQuestion({ token, onCreate, onCancel }: CreateAccountQuestionProps) {
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const email = emailInIdToken(token.idToken);

  // The question replaces what the person was looking at, so it takes the focus once and a screen reader reads it.
  useEffect(() => { headingRef.current?.focus(); }, []);

  async function create() {
    setCreating(true);
    setError(null);
    try {
      await onCreate();
    } catch (err) {
      setError(oauthErrorMessage(err));
      setCreating(false);
    }
  }

  return (
    <section aria-labelledby="create-account-question" className="mt-4 rounded-lg border p-4 space-y-3">
      <h2 id="create-account-question" ref={headingRef} tabIndex={-1} className="text-sm font-medium break-words focus:outline-none">
        There is no SynthCrate account for {email ?? `this ${PROVIDER[token.provider]} account`} yet. Create a listener account?
      </h2>
      {error && <p className="text-xs text-destructive-text" role="alert">{error}</p>}
      <div className="flex gap-2">
        <Button type="button" className="min-h-11 flex-1" disabled={creating} onClick={() => void create()}>
          {creating && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
          Create account
        </Button>
        <Button type="button" variant="outline" className="min-h-11 flex-1" disabled={creating} onClick={onCancel}>
          Cancel
        </Button>
      </div>
      <SignUpTerms />
    </section>
  );
}
