import { describe, it, expect } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";

import authReducer from "@/features/auth/authSlice";
import { PublicPageHeader } from "@/features/public/components/PublicPageHeader";
import type { Role } from "@/shared/types/roles";

// ── Helpers ────────────────────────────────────────────────────────────────────

function makeStore(token: string | null, role: Role | null = null) {
  return configureStore({
    reducer: { auth: authReducer },
    preloadedState: {
      auth: {
        user: token ? { id: "u-001", email: "test@example.com" } : null,
        token,
        role,
        refreshToken: null,
        pendingReferralCode: null,
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
      } as any,
    },
  });
}

function renderHeader(token: string | null = null, role: Role | null = null) {
  render(
    <Provider store={makeStore(token, role)}>
      <MemoryRouter>
        <PublicPageHeader />
      </MemoryRouter>
    </Provider>,
  );
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("PublicPageHeader", () => {
  describe("logged-out state", () => {
    it("renders the brand mark, named 'SynthCrate home', linking to / (UX2)", () => {
      renderHeader(null);
      const brand = screen.getByRole("link", { name: "SynthCrate home" });
      expect(brand).toHaveAttribute("href", "/");
    });

    it("shows the S monogram, not the old pen icon, in the brand mark (UX6)", () => {
      renderHeader(null);
      const brand = screen.getByRole("link", { name: "SynthCrate home" });
      expect(brand.querySelector("svg")).toBeNull();
      const monogram = Array.from(brand.querySelectorAll("span")).find((s) => s.textContent === "S");
      expect(monogram).toBeDefined();
      expect(monogram).toHaveAttribute("aria-hidden", "true");
    });

    it("renders 'Sign in' link pointing to /login", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /sign in/i })).toHaveAttribute("href", "/login");
    });

    it("renders 'Sign up' link pointing to /register", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /sign up/i })).toHaveAttribute(
        "href",
        "/register",
      );
    });

    it("renders 'For creators' link pointing to /creator-register (was 'Register studio')", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /for creators/i })).toHaveAttribute(
        "href",
        "/creator-register",
      );
    });

    it("has no 'studio' text anywhere", () => {
      renderHeader(null);
      expect(screen.getByRole("banner").textContent ?? "").not.toMatch(/studio/i);
      for (const link of screen.getAllByRole("link")) {
        expect(link.getAttribute("aria-label") ?? "").not.toMatch(/studio/i);
      }
    });

    it("does not render the initials avatar button", () => {
      renderHeader(null);
      expect(screen.queryByRole("button", { name: /account menu/i })).not.toBeInTheDocument();
    });
  });

  describe("logged-in state", () => {
    it("renders the initials avatar button", () => {
      renderHeader("fake-token");
      expect(screen.getByRole("button", { name: /account menu/i })).toBeInTheDocument();
    });

    it("does not render 'Sign in', 'Sign up', or 'For creators' links", () => {
      renderHeader("fake-token");
      expect(screen.queryByRole("link", { name: /^sign in$/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: /^sign up$/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: /for creators/i })).not.toBeInTheDocument();
    });

    it("clicking the avatar opens the dropdown menu", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
    });

    it("dropdown contains a 'Dashboard' link", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menuitem", { name: /dashboard/i })).toBeInTheDocument();
    });

    // UX9 (2026-11-28): "Book appointment" (/book) and "Saved" (/saved) pointed at pages that no longer exist.
    it("dropdown has no 'Book appointment' or 'Saved' item", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.queryByRole("menuitem", { name: /book appointment/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("menuitem", { name: /^saved$/i })).not.toBeInTheDocument();
    });

    it("dropdown contains a 'Sign out' button", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menuitem", { name: /sign out/i })).toBeInTheDocument();
    });

    it("clicking outside the dropdown closes it", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
      fireEvent.mouseDown(document.body);
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
    });

    it("pressing Escape closes the dropdown", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
      fireEvent.keyDown(document, { key: "Escape" });
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
    });
  });

  describe("accessibility", () => {
    it("header element has aria-label='Site header'", () => {
      renderHeader(null);
      expect(screen.getByLabelText("Site header")).toBeInTheDocument();
    });

    it("nav has aria-label='Site navigation'", () => {
      renderHeader(null);
      expect(screen.getByLabelText("Site navigation")).toBeInTheDocument();
    });

    it("dropdown has role='menu' and aria-label='Account options'", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menu", { name: /account options/i })).toBeInTheDocument();
    });
  });
});
