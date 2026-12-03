import { describe, it, expect, afterEach, beforeEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { CookieConsentBanner } from "@/shared/components/CookieConsentBanner";

describe("CookieConsentBanner", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    cleanup();
    localStorage.clear();
  });

  it("renders when consent has not been given", () => {
    render(<CookieConsentBanner />);
    expect(screen.getByRole("region", { name: /cookie consent/i })).toBeInTheDocument();
  });

  it("does not render when consent was already given", () => {
    localStorage.setItem("cookie-consent", "accepted");
    render(<CookieConsentBanner />);
    expect(screen.queryByRole("region", { name: /cookie consent/i })).not.toBeInTheDocument();
  });

  it("links to the Privacy Policy for details", () => {
    render(<CookieConsentBanner />);
    expect(screen.getByRole("link", { name: /privacy policy/i })).toHaveAttribute(
      "href",
      "/privacy",
    );
  });

  it("hides itself and persists consent when 'Got it' is clicked", async () => {
    const user = userEvent.setup();
    render(<CookieConsentBanner />);

    await user.click(screen.getByRole("button", { name: /got it/i }));

    expect(screen.queryByRole("region", { name: /cookie consent/i })).not.toBeInTheDocument();
    expect(localStorage.getItem("cookie-consent")).toBe("accepted");
  });

  // SF8 (D29): while it shows, the banner publishes its height so the page can scroll clear of it.
  it("publishes its height as --cookie-banner-h while visible and clears it after 'Got it'", async () => {
    const user = userEvent.setup();
    render(<CookieConsentBanner />);
    expect(document.documentElement.style.getPropertyValue("--cookie-banner-h")).toMatch(/^\d+px$/);

    await user.click(screen.getByRole("button", { name: /got it/i }));
    expect(document.documentElement.style.getPropertyValue("--cookie-banner-h")).toBe("");
  });

  it("sets no height when consent was already given, and clears it on unmount", () => {
    localStorage.setItem("cookie-consent", "accepted");
    const { unmount } = render(<CookieConsentBanner />);
    expect(document.documentElement.style.getPropertyValue("--cookie-banner-h")).toBe("");
    unmount();

    localStorage.clear();
    const second = render(<CookieConsentBanner />);
    expect(document.documentElement.style.getPropertyValue("--cookie-banner-h")).not.toBe("");
    second.unmount();
    expect(document.documentElement.style.getPropertyValue("--cookie-banner-h")).toBe("");
  });

  it("gives 'Got it' the 44 px project target", () => {
    render(<CookieConsentBanner />);
    expect(screen.getByRole("button", { name: /got it/i })).toHaveClass("min-h-11");
  });
});
