import { describe, expect, it } from "vitest";
import { OAUTH_FALLBACK_MESSAGE, oauthErrorMessage } from "../oauthErrorMessage";

describe("oauthErrorMessage (D53, A3)", () => {
  it("shows the server's sentence for a 422", () => {
    expect(oauthErrorMessage({ status: 422, data: { message: "You already have an account. Sign in instead." } }))
      .toBe("You already have an account. Sign in instead.");
  });

  it("falls back when a 422 has no message", () => {
    expect(oauthErrorMessage({ status: 422, data: {} })).toBe(OAUTH_FALLBACK_MESSAGE);
  });

  it.each([
    [{ status: 500, data: { message: "Internal" } }],
    [{ status: 503, data: { message: "Down" } }],
    [{ status: 429, data: { message: "Too many requests. Please slow down." } }],
    [{ status: "FETCH_ERROR", error: "TypeError: Failed to fetch" }],
  ])("keeps the fixed sentence for %o", (err) => {
    expect(oauthErrorMessage(err)).toBe(OAUTH_FALLBACK_MESSAGE);
  });

  it("keeps a plain Error's own message (the Apple popup)", () => {
    expect(oauthErrorMessage(new Error("popup_closed_by_user"))).toBe("popup_closed_by_user");
  });

  it("falls back for anything else", () => {
    expect(oauthErrorMessage("nope")).toBe(OAUTH_FALLBACK_MESSAGE);
    expect(oauthErrorMessage(null)).toBe(OAUTH_FALLBACK_MESSAGE);
  });
});
