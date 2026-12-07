import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { act, render, screen } from "@testing-library/react";

import { GoogleSignInButton } from "@/shared/components/GoogleSignInButton";
import { GSI_SRC, resetGoogleIdentityLoader } from "@/shared/utils/loadGoogleIdentity";

const gsiScripts = () => document.head.querySelectorAll(`script[src="${GSI_SRC}"]`);

/** Lets the loader's promise settle (and React apply what follows). */
const settle = () => act(async () => { await Promise.resolve(); await Promise.resolve(); });

describe("GoogleSignInButton", () => {
  const originalGoogle = window.google;

  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    window.google = originalGoogle;
    vi.useRealTimers();
    gsiScripts().forEach((s) => s.remove());
    resetGoogleIdentityLoader();
  });

  // CE3 (D21): index.html no longer loads Google's script; the button does, once per page.
  it("loads Google's script once, however many buttons mount", () => {
    delete window.google;

    render(<><GoogleSignInButton onCredential={vi.fn()} /><GoogleSignInButton onCredential={vi.fn()} /></>);

    expect(gsiScripts()).toHaveLength(1);
    expect((gsiScripts()[0] as HTMLScriptElement).async).toBe(true);
  });

  it("shows a fallback message and hides the container when Google's script fails to load", async () => {
    delete window.google;
    render(<GoogleSignInButton onCredential={vi.fn()} />);

    gsiScripts()[0].dispatchEvent(new Event("error"));
    await settle();

    expect(screen.getByRole("alert")).toHaveTextContent(/unavailable right now/i);
    expect(screen.getByTestId("google-signin-button")).toHaveClass("hidden");
    // A later mount may try again.
    expect(gsiScripts()).toHaveLength(0);
  });

  it("renders the button once the script has loaded", async () => {
    delete window.google;
    const renderButton = vi.fn();
    render(<GoogleSignInButton onCredential={vi.fn()} />);

    window.google = { accounts: { id: { initialize: vi.fn(), renderButton, prompt: vi.fn(), disableAutoSelect: vi.fn(), cancel: vi.fn() } } };
    gsiScripts()[0].dispatchEvent(new Event("load"));
    await settle();

    expect(renderButton).toHaveBeenCalledTimes(1);
  });

  describe("when the SDK is loaded", () => {
    const initialize   = vi.fn();
    const renderButton = vi.fn((container: HTMLElement) => {
      const iframe = document.createElement("iframe");
      Object.defineProperty(iframe, "clientWidth",  { value: 300, configurable: true });
      Object.defineProperty(iframe, "clientHeight", { value: 40,  configurable: true });
      container.appendChild(iframe);
    });

    beforeEach(() => {
      initialize.mockClear();
      renderButton.mockClear();
      window.google = {
        accounts: {
          id: {
            initialize,
            renderButton,
            prompt:             vi.fn(),
            disableAutoSelect:  vi.fn(),
            cancel:             vi.fn(),
          },
        },
      };
    });

    it("does not show the fallback message once the iframe renders", async () => {
      render(<GoogleSignInButton onCredential={vi.fn()} />);

      await act(async () => {
        await vi.advanceTimersByTimeAsync(2500);
      });

      expect(screen.getByTestId("google-signin-button")).not.toHaveClass("hidden");
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("shows the fallback message when the iframe never renders (0x0)", async () => {
      renderButton.mockImplementation((container: HTMLElement) => {
        container.appendChild(document.createElement("iframe"));
      });

      render(<GoogleSignInButton onCredential={vi.fn()} />);

      await act(async () => {
        await vi.advanceTimersByTimeAsync(2500);
      });

      expect(screen.getByRole("alert")).toHaveTextContent(/unavailable right now/i);
    });

    it("initializes with the credential callback wired to onCredential", async () => {
      const onCredential = vi.fn();
      render(<GoogleSignInButton onCredential={onCredential} />);
      await settle();
      expect(gsiScripts()).toHaveLength(0); // already loaded: nothing appended

      const config = initialize.mock.calls[0][0] as { callback: (r: { credential: string }) => void };
      config.callback({ credential: "test-credential" });

      expect(onCredential).toHaveBeenCalledWith("test-credential");
    });

    // D51 (AS3): a re-sign-in for an account action carries the server's nonce; sign-in and sign-up carry none.
    it("starts Google without a nonce when none is given", async () => {
      render(<GoogleSignInButton onCredential={vi.fn()} />);
      await settle();

      expect(initialize).toHaveBeenCalledTimes(1);
      expect(initialize.mock.calls[0][0]).not.toHaveProperty("nonce");
    });

    it("passes the nonce it is given to Google", async () => {
      render(<GoogleSignInButton onCredential={vi.fn()} nonce="nonce-abc" />);
      await settle();

      expect(initialize).toHaveBeenCalledTimes(1);
      expect(initialize.mock.calls[0][0]).toMatchObject({ nonce: "nonce-abc", auto_select: false });
    });

    it("starts Google again when the nonce changes, and not when only the callback does", async () => {
      const { rerender } = render(<GoogleSignInButton onCredential={vi.fn()} nonce="nonce-1" />);
      await settle();
      rerender(<GoogleSignInButton onCredential={vi.fn()} nonce="nonce-1" />);
      await settle();
      expect(initialize).toHaveBeenCalledTimes(1);

      rerender(<GoogleSignInButton onCredential={vi.fn()} nonce="nonce-2" />);
      await settle();
      expect(initialize).toHaveBeenCalledTimes(2);
      expect(initialize.mock.calls[1][0]).toMatchObject({ nonce: "nonce-2" });
    });
  });
});
