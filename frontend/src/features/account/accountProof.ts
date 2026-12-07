import { useCallback, useState } from "react";
import { useSearchParams } from "react-router-dom";
import type { PasswordlessProof } from "./accountApi";

/** The query parameter an emailed confirmation link carries its token in (D51, AS4). */
export const CONFIRM_PARAM = "confirm";

export const GENERIC_PROOF_FAILURE = "We couldn't confirm it's you. Try again.";
export const LOCKED_OUT_MESSAGE = "Too many attempts. Try again in 15 minutes.";
export const OTHER_ACCOUNT_LINK_MESSAGE =
  "This link was sent to another account. Sign in to the account it was emailed to, then open the link again.";

interface ApiError {
  status?: number | string;
  data?: { message?: unknown; code?: unknown };
}

function asApiError(error: unknown): ApiError | null {
  return typeof error === "object" && error !== null ? (error as ApiError) : null;
}

export function errorStatus(error: unknown): number | null {
  const status = asApiError(error)?.status;
  return typeof status === "number" ? status : null;
}

export function serverMessage(error: unknown): string | null {
  const message = asApiError(error)?.data?.message;
  return typeof message === "string" && message.length > 0 ? message : null;
}

/** Too many confirmation links asked for, or too many failed confirmations (429, code TOO_MANY_ATTEMPTS). */
export function isTooManyAttempts(error: unknown): boolean {
  return errorStatus(error) === 429;
}

/**
 * What to tell someone whose confirmation was refused. The server never says which check failed (AS3), and neither
 * does this: one sentence for every refusal, one for the lockout, one for a link that belongs to another account.
 */
export function proofErrorMessage(error: unknown, fallback: string): string {
  const status = errorStatus(error);
  if (status === 429) return serverMessage(error) ?? LOCKED_OUT_MESSAGE;
  if (status === 404) return OTHER_ACCOUNT_LINK_MESSAGE;
  if (status === 422) return serverMessage(error) ?? GENERIC_PROOF_FAILURE;
  return fallback;
}

/**
 * True when the refusal means the proof itself is spent or wrong, so the person has to confirm again. Other refusals
 * (a password the policy refuses, the address they already have) are checked before the proof, which stays usable.
 */
export function proofWasRefused(error: unknown): boolean {
  const status = errorStatus(error);
  return status === 404 || (status === 422 && serverMessage(error) === GENERIC_PROOF_FAILURE);
}

export interface AccountProofState {
  /** The proof in hand: the emailed link's token (from the URL) or a Google ID token (kept in memory only). */
  proof: PasswordlessProof | null;
  method: "google" | "email-link" | null;
  /** Called with the ID token Google returned. */
  acceptGoogleToken: (idToken: string) => void;
  /** Forgets the proof: a used or refused one can't be sent again. Takes the link's token out of the URL. */
  clear: () => void;
}

/**
 * The confirmation an account without a password has given on this page (D51). An emailed link lands here with its
 * token in `?confirm=`; a Google re-sign-in hands over an ID token. Neither is stored anywhere.
 */
export function useAccountProof(): AccountProofState {
  const [searchParams, setSearchParams] = useSearchParams();
  const [googleIdToken, setGoogleIdToken] = useState<string | null>(null);
  const linkToken = searchParams.get(CONFIRM_PARAM);

  const clear = useCallback(() => {
    setGoogleIdToken(null);
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete(CONFIRM_PARAM);
        return next;
      },
      { replace: true },
    );
  }, [setSearchParams]);

  if (linkToken) return { proof: { confirmationToken: linkToken }, method: "email-link", acceptGoogleToken: setGoogleIdToken, clear };
  if (googleIdToken) return { proof: { googleIdToken }, method: "google", acceptGoogleToken: setGoogleIdToken, clear };
  return { proof: null, method: null, acceptGoogleToken: setGoogleIdToken, clear };
}
