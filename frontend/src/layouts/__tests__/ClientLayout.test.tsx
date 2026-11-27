import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import uiReducer from "@/features/ui/uiSlice";
import notificationsReducer from "@/features/notifications/notificationsSlice";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { authApi } from "@/features/auth/authApi";
import { onboardingApi } from "@/features/help/onboardingApi";
import { ClientLayout } from "@/layouts/ClientLayout";
import { MAIN_CONTENT_ID } from "@/shared/components/SkipToContent";

// ── MSW server ─────────────────────────────────────────────────────────────────

const server = setupServer(
  http.get("http://localhost/api/v1/notifications", () =>
    HttpResponse.json([]),
  ),
  // Onboarding tour: complete by default so it doesn't interfere with unrelated assertions.
  http.get("http://localhost/api/v1/onboarding/tour-status", () =>
    HttpResponse.json({ hasCompletedTour: true }),
  ),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterAll(() => server.close());

// ── Helpers ────────────────────────────────────────────────────────────────────

type StoreOverrides = {
  readOnlyError?:   string | null;
  studioSuspended?: boolean;
  planLimitError?:  string | null;
  impersonationScopeError?:     string | null;
  impersonationSessionExpired?: boolean;
};

function makeStore(overrides: StoreOverrides = {}) {
  return configureStore({
    reducer: {
      auth:                            authReducer,
      ui:                              uiReducer,
      notifications:                   notificationsReducer,
      [notificationsApi.reducerPath]:  notificationsApi.reducer,
      [authApi.reducerPath]:           authApi.reducer,
      [onboardingApi.reducerPath]:     onboardingApi.reducer,
    },
    middleware: (gd) => gd().concat(
      notificationsApi.middleware, authApi.middleware, onboardingApi.middleware,
    ),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u1", email: "client@test.com" }, token: "fake", role: "listener", pendingReferralCode: null, impersonation: null } as any,
      ui:   { readOnlyError: overrides.readOnlyError ?? null, sessionExpired: false, studioSuspended: overrides.studioSuspended ?? false, planLimitError: overrides.planLimitError ?? null, impersonationScopeError: overrides.impersonationScopeError ?? null, impersonationSessionExpired: overrides.impersonationSessionExpired ?? false },
    },
  });
}

function renderLayout(overrides: StoreOverrides = {}, initialPath = "/discover") {
  const store = makeStore(overrides);
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route element={<ClientLayout />}>
            <Route path="/discover"                element={<div data-testid="outlet" />} />
            <Route path="/account/change-password" element={<div data-testid="outlet" />} />
            <Route path="/account/change-email"    element={<div data-testid="outlet" />} />
          </Route>
          <Route path="/login" element={<div data-testid="login-page" />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

afterEach(() => { server.resetHandlers(); cleanup(); });

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("ClientLayout", () => {
  it("the first Tab stop is Skip to content, and Enter moves focus to the page (WCAG 2.4.1)", async () => {
    const user = userEvent.setup();
    renderLayout();
    await screen.findByTestId("outlet");
    await user.tab();
    const skip = screen.getByRole("link", { name: "Skip to content" });
    expect(skip).toHaveFocus();
    await user.keyboard("{Enter}");
    expect(document.getElementById(MAIN_CONTENT_ID)).toHaveFocus();
    expect(document.getElementById(MAIN_CONTENT_ID)).toContainElement(screen.getByTestId("outlet"));
  });

  it("scopes the After Hours palette to its root element (DEC01)", () => {
    renderLayout();
    const themed = document.querySelectorAll<HTMLElement>("[data-theme=\"after-hours\"]");
    expect(themed).toHaveLength(1);
    // The attribute sits on the layout's outermost element: header and page both inherit it.
    expect(themed[0]).toContainElement(screen.getByRole("banner"));
    expect(themed[0]).toContainElement(screen.getByTestId("outlet"));
    expect(themed[0].parentElement?.closest("[data-theme]")).toBeNull();
  });

  it("has the sidebar toggle in the header (always on screen), not inside the sidebar", () => {
    renderLayout();
    const header = screen.getByRole("banner");
    expect(within(header).getByRole("button", { name: "Collapse sidebar" })).toBeInTheDocument();
    const aside = screen.getByRole("complementary", { name: /sidebar/i });
    expect(within(aside).queryByRole("button", { name: /collapse sidebar/i })).not.toBeInTheDocument();
  });

  it("renders the brand name", () => {
    renderLayout();
    expect(screen.getByText("SynthCrate")).toBeInTheDocument();
  });

  // The template's client menu (book, messages, designs, forms, profile, saved cards) was tattoo-studio
  // surfaces removed in the extraction (2026-11-25); the listener's real menu arrives with the risk-areas run.
  it("renders the listener nav: Discover, then the Account section", () => {
    renderLayout();
    expect(screen.getByRole("link", { name: /^discover$/i })).toHaveAttribute("href", "/discover");
    expect(screen.getByText("Account")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /change password/i })).toHaveAttribute("href", "/account/change-password");
    expect(screen.getByRole("link", { name: /change email/i })).toHaveAttribute("href", "/account/change-email");
    for (const name of [/book appointment/i, /^messages$/i, /my designs/i, /payment methods/i]) {
      expect(screen.queryByRole("link", { name })).not.toBeInTheDocument();
    }
  });

  it("renders the UserChip with the logged-in user's identifier", () => {
    renderLayout();
    // email prefix "listener" becomes the display name (no name field)
    expect(screen.getByText("client")).toBeInTheDocument();
    expect(screen.getByText("Listener")).toBeInTheDocument();
  });

  it("does not show Log out as a persistent top-level button", () => {
    renderLayout();
    expect(screen.queryByRole("button", { name: /log out/i })).not.toBeInTheDocument();
  });

  it("reveals Log out inside the user menu dropdown on click", async () => {
    const user = userEvent.setup();
    renderLayout();
    await user.click(screen.getByRole("button", { name: /user menu/i }));
    expect(await screen.findByRole("button", { name: /log out/i })).toBeInTheDocument();
  });

  it("clicking Log out clears the Redux auth state", async () => {
    const user  = userEvent.setup();
    const store = renderLayout();

    await user.click(screen.getByRole("button", { name: /user menu/i }));
    await user.click(await screen.findByRole("button", { name: /log out/i }));

    expect(store.getState().auth.user).toBeNull();
    expect(store.getState().auth.token).toBeNull();
  });

  it("clicking Log out navigates to /login", async () => {
    const user = userEvent.setup();
    renderLayout();

    await user.click(screen.getByRole("button", { name: /user menu/i }));
    await user.click(await screen.findByRole("button", { name: /log out/i }));

    expect(screen.getByTestId("login-page")).toBeInTheDocument();
  });

  it("outlet renders its child route", () => {
    renderLayout({}, "/discover");
    expect(screen.getByTestId("outlet")).toBeInTheDocument();
  });

  it("ReadOnlyBanner is hidden when there is no read-only error", () => {
    renderLayout({ readOnlyError: null });
    expect(screen.queryByRole("button", { name: /dismiss/i })).not.toBeInTheDocument();
  });

  it("ReadOnlyBanner is visible when readOnlyError is set in ui state", () => {
    renderLayout({ readOnlyError: "This action is blocked in read-only mode." });
    // A client is told to contact the studio, with no link to owner-only Billing.
    expect(screen.getByText(/contact the studio directly/i)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /dismiss/i })).toBeInTheDocument();
  });

  it("PlanLimitBanner is hidden when there is no plan limit error", () => {
    renderLayout({ planLimitError: null, impersonationScopeError: null, impersonationSessionExpired: false });
    expect(screen.queryByText(/upgrade the plan/i)).not.toBeInTheDocument();
  });

  it("PlanLimitBanner is visible for client role but with no upgrade link (client can't act on billing)", () => {
    renderLayout({ planLimitError: "This studio's plan allows up to 6 artists. Upgrade the plan to continue.", impersonationScopeError: null, impersonationSessionExpired: false });
    expect(screen.getByText(/allows up to 6 artists/i)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByText(/ask the studio owner to upgrade the plan/i)).toBeInTheDocument();
  });

  it("active nav link gets the primary highlight class", () => {
    renderLayout({}, "/discover");
    expect(screen.getByRole("link", { name: /^discover$/i }).className).toMatch(/bg-primary/);
    expect(screen.getByRole("link", { name: /change password/i }).className).not.toMatch(/bg-primary/);
  });

  it("renders a mobile nav drawer trigger", () => {
    renderLayout();
    expect(screen.getByRole("button", { name: /open navigation menu/i })).toBeInTheDocument();
  });

  it("opening the drawer and clicking a nav item navigates and closes it", async () => {
    const user = userEvent.setup();
    renderLayout({}, "/discover");
    await user.click(screen.getByRole("button", { name: /open navigation menu/i }));

    const drawer = await screen.findByRole("dialog");
    await user.click(within(drawer).getByRole("link", { name: /change email/i }));

    await screen.findByTestId("outlet");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });
});
