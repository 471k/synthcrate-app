import { describe, it, expect } from "vitest";

import {
  GENERIC_PROOF_FAILURE, LOCKED_OUT_MESSAGE, OTHER_ACCOUNT_LINK_MESSAGE,
  errorStatus, isTooManyAttempts, proofErrorMessage, proofWasRefused, serverMessage,
} from "@/features/account/accountProof";

const apiError = (status: number, message?: string) => ({ status, data: message === undefined ? {} : { status, message } });

describe("accountProof: what a refused confirmation tells the person (D51, AS3)", () => {
  it("reads the status and the server's message, and nothing from other shapes", () => {
    expect(errorStatus(apiError(422, "x"))).toBe(422);
    expect(serverMessage(apiError(422, "x"))).toBe("x");
    expect(errorStatus({ status: "FETCH_ERROR", error: "offline" })).toBeNull();
    expect(serverMessage({ status: "FETCH_ERROR", error: "offline" })).toBeNull();
    expect(errorStatus(undefined)).toBeNull();
    expect(serverMessage(null)).toBeNull();
    expect(serverMessage(apiError(422, ""))).toBeNull();
  });

  it("uses the server's sentence for a 422 and the generic one when there is none", () => {
    expect(proofErrorMessage(apiError(422, GENERIC_PROOF_FAILURE), "fallback")).toBe(GENERIC_PROOF_FAILURE);
    expect(proofErrorMessage(apiError(422, "Enter your password to confirm."), "fallback")).toBe("Enter your password to confirm.");
    expect(proofErrorMessage(apiError(422), "fallback")).toBe(GENERIC_PROOF_FAILURE);
  });

  it("says a 404 link belongs to another account, whatever the body says", () => {
    expect(proofErrorMessage(apiError(404, "Not found."), "fallback")).toBe(OTHER_ACCOUNT_LINK_MESSAGE);
  });

  it("shows the lockout for a 429, with the server's wording when it has one", () => {
    expect(proofErrorMessage(apiError(429, "Too many attempts. Try again in 15 minutes."), "fallback"))
      .toBe("Too many attempts. Try again in 15 minutes.");
    expect(proofErrorMessage(apiError(429), "fallback")).toBe(LOCKED_OUT_MESSAGE);
    expect(isTooManyAttempts(apiError(429))).toBe(true);
    expect(isTooManyAttempts(apiError(422))).toBe(false);
  });

  it("falls back for a server or network error, without echoing it", () => {
    expect(proofErrorMessage(apiError(500, "NullReferenceException at ..."), "Please try again.")).toBe("Please try again.");
    expect(proofErrorMessage({ status: "FETCH_ERROR", error: "offline" }, "Please try again.")).toBe("Please try again.");
  });

  it("treats only a failed confirmation as spent: the generic 422 and the 404", () => {
    expect(proofWasRefused(apiError(422, GENERIC_PROOF_FAILURE))).toBe(true);
    expect(proofWasRefused(apiError(404, "Not found."))).toBe(true);
    // Checked before the proof, which is still good: a refused password, the same address, the lockout, a server error.
    expect(proofWasRefused(apiError(422, "Passwords must have at least one digit."))).toBe(false);
    expect(proofWasRefused(apiError(429, "Too many attempts. Try again in 15 minutes."))).toBe(false);
    expect(proofWasRefused(apiError(500))).toBe(false);
  });
});
