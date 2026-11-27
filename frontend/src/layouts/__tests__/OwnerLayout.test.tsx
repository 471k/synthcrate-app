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
import { billingApi } from "@/features/billing/billingApi";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { authApi } from "@/features/auth/authApi";
import { onboardingApi } from "@/features/help/onboardingApi";
import { artistsApi } from "@/features/artists/artistsApi";
import { conductReportsApi } from "@/features/conduct-reports/conductReportsApi";
import { OwnerLayout } from "@/layouts/OwnerLayout";
import { MAIN_CONTENT_ID } from "@/shared/components/SkipToContent";

// ── Seed data ──────────────────────────────────────────────────────────────────



const MY_ARTIST_PROFILE = {
  id:              "art-owner-1",
  studioId:        "stud-0001",
  userId:          "u3",
  firstName:       "Owner",
  lastName:        "Artist",
  email:           "owner@ink.test",
  isActive:        true,
  avatarUrl:       null,
  portfolioImages: [],
  slug:            "owner-artist",
  createdAt:       "2026-01-01T00:00:00Z",
  updatedAt:       "2026-01-01T00:00:00Z",
};

const SUBSCRIPTION_ACTIVE = {
  id:                   "sub-0001",
  studioId:             "stud-0001",
  planId:               null,
  pendingPlanId:        null,
  status:               "Active",
  trialExpiresAt:       "2099-01-01T00:00:00Z",
  currentPeriodEnd:     "2099-02-01T00:00:00Z",
  gracePeriodEnd:       "2099-02-08T00:00:00Z",
  stripeSubscriptionId: null,
};

// ── MSW server ─────────────────────────────────────────────────────────────────

const server = setupServer(
  http.get("http://localhost/api/v1/billing/subscription", () =>
    HttpResponse.json(SUBSCRIPTION_ACTIVE),
  ),
  http.get("http://localhost/api/v1/notifications", () =>
    HttpResponse.json([]),
  ),
  // Onboarding tour: complete by default so it doesn't interfere with unrelated assertions.
  http.get("http://localhost/api/v1/onboarding/tour-status", () =>
    HttpResponse.json({ hasCompletedTour: true }),
  ),
  // No linked artist profile by default — a normal 404, same as ArtistLayout expects for every artist.
  http.get("http://localhost/api/v1/artists/me", () =>
    HttpResponse.json({ message: "Not found" }, { status: 404 }),
  ),
  http.get("http://localhost/api/v1/studios/me/conduct-reports", () =>
    HttpResponse.json([]),
  ),
  http.get("http://localhost/api/v1/artists/me/conduct-reports", () =>
    HttpResponse.json([]),
  ),
  http.get("http://localhost/api/v1/conversations/unread-count", () =>
    HttpResponse.json(0),
  ),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

// ── Helpers ────────────────────────────────────────────────────────────────────

type StoreOverrides = {
  readOnlyError?:  string | null;
  planLimitError?: string | null;
  impersonationScopeError?:     string | null;
  impersonationSessionExpired?: boolean;
};

function makeStore(overrides: StoreOverrides = {}) {
  return configureStore({
    reducer: {
      auth:                            authReducer,
      ui:                              uiReducer,
      notifications:                   notificationsReducer,
      [billingApi.reducerPath]:        billingApi.reducer,
      [notificationsApi.reducerPath]:  notificationsApi.reducer,
      [onboardingApi.reducerPath]:     onboardingApi.reducer,
      [authApi.reducerPath]:           authApi.reducer,
      [artistsApi.reducerPath]:        artistsApi.reducer,
      [conductReportsApi.reducerPath]: conductReportsApi.reducer,
    },
    middleware: (gd) => gd().concat(
      billingApi.middleware, notificationsApi.middleware, onboardingApi.middleware,
      authApi.middleware, artistsApi.middleware, conductReportsApi.middleware,
    ),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u3", email: "owner@ink.test" }, token: "fake", role: "label_manager", pendingReferralCode: null, impersonation: null } as any,
      ui:   { readOnlyError: overrides.readOnlyError ?? null, sessionExpired: false, studioSuspended: false, planLimitError: overrides.planLimitError ?? null, impersonationScopeError: overrides.impersonationScopeError ?? null, impersonationSessionExpired: overrides.impersonationSessionExpired ?? false },
    },
  });
}

function renderLayout(overrides: StoreOverrides = {}, initialPath = "/artists/me") {
  const store = makeStore(overrides);
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route element={<OwnerLayout />}>
            <Route path="/artists/me"      element={<div data-testid="outlet" />} />
            <Route path="/conduct-reports" element={<div data-testid="reports-outlet" />} />
            <Route path="/notifications"   element={<div data-testid="outlet" />} />
            <Route path="/promo-codes"     element={<div data-testid="outlet" />} />
            <Route path="/billing"         element={<div data-testid="outlet" />} />
          </Route>
          <Route path="/login" element={<div data-testid="login-page" />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}


// ── Tests ──────────────────────────────────────────────────────────────────────

describe("OwnerLayout", () => {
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

  it("renders the brand name", () => {
    renderLayout();
    expect(screen.getByText("SynthCrate")).toBeInTheDocument();
  });

  // The template's owner menu (dashboard, schedule, people, client work, payments, manage studio) ran a tattoo
  // studio and went with the extraction (2026-11-25); the owner is the dormant label_manager until labels exist.
  it("renders the owner nav: the profile and conduct reports", () => {
    renderLayout();
    expect(screen.getByRole("link", { name: /^my profile$/i })).toHaveAttribute("href", "/artists/me");
    expect(screen.getByRole("link", { name: /conduct reports/i })).toHaveAttribute("href", "/conduct-reports");
  });

  // Promo Codes and Billing are dormant modules, off by default on both sides (P4): no section, no links, and
  // the subscription is not fetched, since its endpoint is not mapped.
  it("shows no Dormant section and fetches no subscription while those modules are off", async () => {
    let subscriptionCalls = 0;
    server.use(http.get("http://localhost/api/v1/billing/subscription", () => {
      subscriptionCalls++;
      return HttpResponse.json(SUBSCRIPTION_ACTIVE);
    }));
    renderLayout();
    expect(screen.queryByText("Dormant")).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /^promo codes$/i })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /^billing$/i })).not.toBeInTheDocument();
    await screen.findByRole("link", { name: /^my profile$/i });
    expect(subscriptionCalls).toBe(0);
  });

  it("carries no link to a removed tattoo-studio surface", () => {
    renderLayout();
    for (const name of [/^dashboard$/i, /^schedule$/i, /^messages$/i, /^clients$/i, /^designs$/i, /^payments$/i, /studio settings/i]) {
      expect(screen.queryByRole("link", { name })).not.toBeInTheDocument();
    }
  });

  it("Notifications is not a top-nav link (access via header bell icon)", () => {
    renderLayout();
    // The NotificationBell in the header handles notifications — no nav link
    expect(screen.queryByRole("link", { name: /^notifications$/i })).not.toBeInTheDocument();
  });

  it("renders the UserChip with the logged-in owner's identifier", () => {
    renderLayout();
    expect(screen.getByText("owner")).toBeInTheDocument();
    expect(screen.getByText("Label manager")).toBeInTheDocument();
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
    renderLayout({}, "/artists/me");
    expect(screen.getByTestId("outlet")).toBeInTheDocument();
  });

  it("ReadOnlyBanner is hidden when there is no read-only error", () => {
    renderLayout({ readOnlyError: null });
    expect(screen.queryByRole("button", { name: /dismiss/i })).not.toBeInTheDocument();
  });

  it("ReadOnlyBanner is visible when readOnlyError is set in ui state", () => {
    renderLayout({ readOnlyError: "Studio is in grace period — read-only mode." });
    expect(screen.getByText(/read-only mode/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /dismiss/i })).toBeInTheDocument();
  });

  it("PlanLimitBanner is hidden when there is no plan limit error", () => {
    renderLayout({ planLimitError: null, impersonationScopeError: null, impersonationSessionExpired: false });
    expect(screen.queryByText(/upgrade the plan/i)).not.toBeInTheDocument();
  });

  it("PlanLimitBanner is visible when planLimitError is set in ui state", () => {
    renderLayout({ planLimitError: "This studio's plan allows up to 6 artists. Upgrade the plan to continue.", impersonationScopeError: null, impersonationSessionExpired: false });
    expect(screen.getByText(/allows up to 6 artists/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /manage subscription/i })).toBeInTheDocument();
  });

  it("active nav link gets the primary highlight class", () => {
    renderLayout({}, "/conduct-reports");
    expect(screen.getByRole("link", { name: /conduct reports/i }).className).toMatch(/bg-primary/);
    expect(screen.getByRole("link", { name: /^my profile$/i }).className).not.toMatch(/bg-primary/);
  });

  it("the sidebar collapses to an icon rail", async () => {
    const user = userEvent.setup();
    renderLayout();
    await user.click(screen.getByRole("button", { name: /collapse sidebar/i }));
    expect(screen.queryByText("Dormant")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /expand sidebar/i })).toBeInTheDocument();
  });

  it("renders a mobile nav drawer trigger", () => {
    renderLayout();
    expect(screen.getByRole("button", { name: /open navigation menu/i })).toBeInTheDocument();
  });

  it("opening the drawer and clicking a nav item navigates and closes it", async () => {
    const user = userEvent.setup();
    renderLayout({}, "/artists/me");
    await user.click(screen.getByRole("button", { name: /open navigation menu/i }));

    const drawer = await screen.findByRole("dialog");
    await user.click(within(drawer).getByRole("link", { name: /conduct reports/i }));

    await screen.findByTestId("reports-outlet");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  // The Owner/Artist mode switch and the artist-mode menu went with the tattoo studio (extraction, 2026-11-25).
  it("renders no Owner/Artist switch, even for an owner with an artist profile", async () => {
    server.use(
      http.get("http://localhost/api/v1/artists/me", () => HttpResponse.json(MY_ARTIST_PROFILE)),
    );
    const user = userEvent.setup();
    renderLayout();
    await screen.findByTestId("outlet");
    await user.click(screen.getByRole("button", { name: /open navigation menu/i }));
    await screen.findByRole("dialog");
    expect(screen.queryAllByRole("tablist", { name: /switch between owner and artist/i })).toHaveLength(0);
  });
});

// The label-manager tour is a stub with no steps (labelManagerTour.ts) while the role is dormant: a pending tour must not open
// an empty dialog over the page.
describe("OwnerLayout: the onboarding tour stub", () => {
  it("does not open a tour while the owner tour has no steps", async () => {
    server.use(
      http.get("http://localhost/api/v1/onboarding/tour-status", () => HttpResponse.json({ hasCompletedTour: false })),
    );
    renderLayout();
    await screen.findByTestId("outlet");
    await new Promise((r) => setTimeout(r, 1500));
    expect(screen.queryByText(/^1 \/ \d+$/)).not.toBeInTheDocument();
  });
});
