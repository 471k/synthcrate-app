import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { accountApi } from "@/features/account/accountApi";
import authReducer from "@/features/auth/authSlice";
import uiReducer from "@/features/ui/uiSlice";
import notificationsReducer from "@/features/notifications/notificationsSlice";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { artistsApi } from "@/features/artists/artistsApi";
import type { ArtistResponse } from "@/features/artists/artistsApi";
import { authApi } from "@/features/auth/authApi";
import { onboardingApi } from "@/features/help/onboardingApi";
import { moderationApi } from "@/features/moderation/moderationApi";
import { ArtistLayout } from "@/layouts/ArtistLayout";
import { MAIN_CONTENT_ID } from "@/shared/components/SkipToContent";

// ── Seed data ──────────────────────────────────────────────────────────────────

const MY_ARTIST: ArtistResponse = {
  id:              "artist-u2",
  userId:          "u2",
  firstName:       "Test",
  lastName:        "Artist",
  email:           "artist@ink.test",
  isActive:        true,
  avatarUrl:       null,
  slug: null,
  createdAt:       "2024-01-01T00:00:00Z",
  updatedAt:       "2024-01-01T00:00:00Z",
  bio: null, profileImageUrl: null, headerImageUrl: null,
};

// ── MSW server ─────────────────────────────────────────────────────────────────

const server = setupServer(
  http.get("http://localhost/api/v1/notifications", () =>
    HttpResponse.json([]),
  ),
  http.get("http://localhost/api/v1/artists/me", () =>
    HttpResponse.json(MY_ARTIST),
  ),
  // Onboarding tour: complete by default so it doesn't interfere with unrelated assertions.
  http.get("http://localhost/api/v1/onboarding/tour-status", () =>
    HttpResponse.json({ hasCompletedTour: true }),
  ),
  http.get("http://localhost/api/v1/creator/moderation", () =>
    HttpResponse.json([]),
  ),
  http.get("http://localhost/api/v1/conversations/unread-count", () =>
    HttpResponse.json(0),
  ),
  // The layout loads the artist's studio (country + currency) so staff screens can show lek.
  http.get("http://localhost/api/v1/studios/me", () =>
    HttpResponse.json({ id: "t1", countryCode: "AL", currency: "ALL" }),
  ),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterAll(() => server.close());

// ── Helpers ────────────────────────────────────────────────────────────────────

type StoreOverrides = {
  readOnlyError?:   string | null;
  planLimitError?:  string | null;
};

function makeStore(overrides: StoreOverrides = {}) {
  return configureStore({
    reducer: {
      auth:                            authReducer,
      ui:                              uiReducer,
      notifications:                   notificationsReducer,
      [notificationsApi.reducerPath]:  notificationsApi.reducer,
      [artistsApi.reducerPath]:        artistsApi.reducer,
      [onboardingApi.reducerPath]:     onboardingApi.reducer,
      [authApi.reducerPath]:           authApi.reducer,
      [moderationApi.reducerPath]:     moderationApi.reducer,
      [accountApi.reducerPath]:     accountApi.reducer,
    },
    middleware: (gd) => gd().concat(
      notificationsApi.middleware, artistsApi.middleware, onboardingApi.middleware,
      authApi.middleware, moderationApi.middleware, accountApi.middleware,
    ),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u2", email: "artist@ink.test" }, token: "fake", role: "creator", pendingReferralCode: null } as any,
      ui:   { readOnlyError: overrides.readOnlyError ?? null, sessionExpired: false, planLimitError: overrides.planLimitError ?? null },
    },
  });
}

function renderLayout(overrides: StoreOverrides = {}, initialPath = "/creator/moderation") {
  const store = makeStore(overrides);
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route element={<ArtistLayout />}>
            <Route path="/creator/moderation"      element={<div data-testid="outlet" />} />
            <Route path="/notifications"           element={<div data-testid="outlet" />} />
            <Route path="/artists/:id"             element={<div data-testid="portfolio-page" />} />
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

describe("ArtistLayout", () => {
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

  it("paints the canvas itself and holds the header and the page (the palette is on :root, D63)", () => {
    renderLayout();
    const root = screen.getByRole("banner").closest(".min-h-screen");
    expect(root).toHaveClass("bg-background");
    expect(root).toContainElement(screen.getByTestId("outlet"));
  });

  it("has the sidebar toggle in the header (always on screen), not inside the sidebar", () => {
    renderLayout();
    const header = screen.getByRole("banner");
    expect(within(header).getByRole("button", { name: "Collapse sidebar" })).toBeInTheDocument();
    const aside = screen.getByRole("complementary", { name: /sidebar/i });
    expect(within(aside).queryByRole("button", { name: /collapse sidebar/i })).not.toBeInTheDocument();
  });

  // D68 (PD191): the token of these tests doesn't say the email is confirmed, so the server is asked.
  it("asks a creator whose email isn't confirmed to confirm it, above the page", async () => {
    server.use(http.get("http://localhost/api/v1/account/me", () =>
      HttpResponse.json({ email: "artist@ink.test", hasPassword: true, signInMethods: ["password"], emailConfirmed: false })));
    renderLayout();
    const notice = await screen.findByRole("region", { name: "Confirm your email" });
    expect(document.getElementById(MAIN_CONTENT_ID)).toContainElement(notice);
    expect(within(notice).getByRole("button", { name: "Send the link again" })).toBeInTheDocument();
  });

  it("asks nothing of a creator whose email is confirmed", async () => {
    let asked = false;
    server.use(http.get("http://localhost/api/v1/account/me", () => {
      asked = true;
      return HttpResponse.json({ email: "artist@ink.test", hasPassword: true, signInMethods: ["password"], emailConfirmed: true });
    }));
    renderLayout();
    await vi.waitFor(() => { expect(asked).toBe(true); });
    await screen.findByRole("link", { name: /my profile/i });
    expect(screen.queryByRole("region", { name: "Confirm your email" })).not.toBeInTheDocument();
  });

  it("renders the brand name", () => {
    renderLayout();
    expect(screen.getByText("SynthCrate")).toBeInTheDocument();
  });

  // The template's artist menu (today, schedule, clients, messages, designs, forms, deposit rules, earnings)
  // was tattoo-studio surfaces removed in the extraction (2026-11-25); the creator's real menu arrives with
  // the risk-areas run.
  it("renders the static creator nav links", () => {
    renderLayout();
    expect(screen.getByRole("link", { name: /moderation notices/i })).toHaveAttribute("href", "/creator/moderation");
    expect(screen.getByRole("link", { name: /^notifications$/i })).toHaveAttribute("href", "/notifications");
    for (const name of [/^schedule$/i, /^clients$/i, /^messages$/i, /^designs$/i, /deposit rules/i]) {
      expect(screen.queryByRole("link", { name })).not.toBeInTheDocument();
    }
  });

  it("shows 'My profile' nav link once the artist record loads", async () => {
    renderLayout();
    expect(await screen.findByRole("link", { name: /my profile/i })).toBeInTheDocument();
  });

  it("'My profile' link points to the artist's own profile page", async () => {
    renderLayout();
    const link = await screen.findByRole("link", { name: /my profile/i });
    expect(link).toHaveAttribute("href", `/artists/${MY_ARTIST.id}`);
  });

  it("renders the UserChip with the logged-in artist's identifier", () => {
    renderLayout();
    expect(screen.getByText("artist")).toBeInTheDocument();
    expect(screen.getByText("Creator")).toBeInTheDocument();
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
    renderLayout({}, "/creator/moderation");
    expect(screen.getByTestId("outlet")).toBeInTheDocument();
  });

  it("ReadOnlyBanner is hidden when there is no read-only error", () => {
    renderLayout({ readOnlyError: null });
    expect(screen.queryByRole("button", { name: /dismiss/i })).not.toBeInTheDocument();
  });

  it("ReadOnlyBanner is visible when readOnlyError is set in ui state", () => {
    renderLayout({ readOnlyError: "Grace period: studio is in read-only mode." });
    // A creator gets the neutral sentence, not the server's owner-facing one, and no link to owner-only Billing.
    expect(screen.getByText(/changes can't be saved right now/i)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /dismiss/i })).toBeInTheDocument();
  });

  it("PlanLimitBanner is hidden when there is no plan limit error", () => {
    renderLayout({ planLimitError: null });
    expect(screen.queryByText(/upgrade the plan/i)).not.toBeInTheDocument();
  });

  it("PlanLimitBanner is visible for artist role but with no upgrade link (artist can't act on billing)", () => {
    renderLayout({ planLimitError: "This studio's plan allows up to 6 artists. Upgrade the plan to continue." });
    expect(screen.getByText(/allows up to 6 artists/i)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByText(/this account has reached a plan limit/i)).toBeInTheDocument();
  });

  it("active nav link gets the primary background class", () => {
    renderLayout({}, "/creator/moderation");
    expect(screen.getByRole("link", { name: /moderation notices/i }).className).toMatch(/bg-primary/);
    expect(screen.getByRole("link", { name: /^notifications$/i }).className).not.toMatch(/bg-primary/);
  });

  it("renders a mobile nav drawer trigger", () => {
    renderLayout();
    expect(screen.getByRole("button", { name: /open navigation menu/i })).toBeInTheDocument();
  });

  it("opening the drawer includes the conditional 'My profile' item once the artist record loads", async () => {
    const user = userEvent.setup();
    renderLayout();
    await user.click(screen.getByRole("button", { name: /open navigation menu/i }));

    const portfolioLinks = await screen.findAllByRole("link", { name: /my profile/i });
    expect(portfolioLinks.length).toBeGreaterThanOrEqual(1);
  });

  it("opening the drawer and clicking a nav item navigates and closes it", async () => {
    const user = userEvent.setup();
    renderLayout({}, "/creator/moderation");
    await user.click(screen.getByRole("button", { name: /open navigation menu/i }));

    const drawer = await screen.findByRole("dialog");
    await user.click(within(drawer).getByRole("link", { name: /^notifications$/i }));

    await screen.findByTestId("outlet");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });
});
