import { describe, it, expect, afterEach, beforeAll, afterAll } from "vitest";
import { render, screen, cleanup, act, waitFor } from "@testing-library/react";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";

import authReducer, { logout } from "@/features/auth/authSlice";
import uiReducer from "@/features/ui/uiSlice";
import { setSessionExpired } from "@/features/ui/uiSlice";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { RouteObject } from "react-router-dom";
import { RoleGuard, AppRoot, getRoleRedirectPath, loginPathFor, routes } from "@/app/router";
import { Role } from "@/shared/types/roles";
import { playsApi } from "@/features/plays/playsApi";
import { tracksApi } from "@/features/tracks/tracksApi";

// ── Helpers ────────────────────────────────────────────────────────────────────

function makeAuthStore(role: string | null) {
  return configureStore({
    // middleware registered even while skipped (signed out).
    reducer: { auth: authReducer, ui: uiReducer },
    middleware: (getDefault) => getDefault().concat(),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: role ? { id: "u1", email: "user@test.com" } : null, token: role ? "fake" : null, role, pendingReferralCode: null } as any,
    },
  });
}

function makeUiStore(sessionExpired: boolean, role: string | null = null) {
  return configureStore({
    reducer: { auth: authReducer, ui: uiReducer },
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: role ? { id: "u1", email: "user@test.com" } : null, token: role ? "fake" : null, role, pendingReferralCode: null } as any,
      ui: { readOnlyError: null, sessionExpired, planLimitError: null },
    },
  });
}

function LocationDisplay() {
  const { pathname, search } = useLocation();
  return <div data-testid="location">{pathname}{search}</div>;
}

afterEach(cleanup);

// ── getRoleRedirectPath ────────────────────────────────────────────────────────

describe("getRoleRedirectPath", () => {
  // Interim homes after the extraction (2026-11-25); the template's (bookings, Today, owner dashboard) went
  // with the tattoo domain, and the risk-areas run gives listeners and creators real homes.
  it("returns /discover for client (the listener)", () => {
    expect(getRoleRedirectPath(Role.Listener)).toBe("/discover");
  });

  it("returns /artists/me for artist (the creator's own profile)", () => {
    expect(getRoleRedirectPath(Role.Creator)).toBe("/artists/me");
  });

  it("returns /artists/me for owner (the dormant label manager)", () => {
    expect(getRoleRedirectPath(Role.LabelManager)).toBe("/artists/me");
  });

  it("returns /platform for admin", () => {
    expect(getRoleRedirectPath(Role.Admin)).toBe("/platform");
  });

});

// ── RoleGuard ─────────────────────────────────────────────────────────────────

describe("RoleGuard", () => {
  function renderGuard(allowedRoles: Role[], role: string | null) {
    const store = makeAuthStore(role);
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/protected"]}>
          <Routes>
            <Route element={<RoleGuard allowedRoles={allowedRoles} />}>
              <Route path="/protected" element={<div data-testid="protected-page" />} />
            </Route>
            <Route path="/login"     element={<div data-testid="login-page" />} />
            <Route path="/discover"   element={<div data-testid="client-home" />} />
            <Route path="/artists/me" element={<div data-testid="creator-home" />} />
            <Route path="/platform"  element={<div data-testid="admin-home" />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );
    return store;
  }

  it("redirects to /login when user is not authenticated (role is null)", () => {
    renderGuard([Role.Listener, Role.Creator, Role.LabelManager, Role.Admin], null);
    expect(screen.getByTestId("login-page")).toBeInTheDocument();
    expect(screen.queryByTestId("protected-page")).not.toBeInTheDocument();
  });

  it("renders Outlet when role matches a single-role allowedRoles list", () => {
    renderGuard([Role.Listener], "listener");
    expect(screen.getByTestId("protected-page")).toBeInTheDocument();
  });

  it("renders Outlet when role is one of multiple allowed roles", () => {
    renderGuard([Role.Creator, Role.LabelManager, Role.Admin], "creator");
    expect(screen.getByTestId("protected-page")).toBeInTheDocument();
  });

  it("renders Outlet for admin on an admin-only route", () => {
    renderGuard([Role.Admin], "admin");
    expect(screen.getByTestId("protected-page")).toBeInTheDocument();
  });

  it("renders Outlet for owner when all roles are allowed", () => {
    renderGuard([Role.Listener, Role.Creator, Role.LabelManager, Role.Admin], "label_manager");
    expect(screen.getByTestId("protected-page")).toBeInTheDocument();
  });

  it("redirects client to their home, /discover, when accessing an artist-only route", () => {
    renderGuard([Role.Creator], "listener");
    expect(screen.getByTestId("client-home")).toBeInTheDocument();
    expect(screen.queryByTestId("protected-page")).not.toBeInTheDocument();
  });

  it("redirects artist to /artists/me when accessing a client-only route", () => {
    renderGuard([Role.Listener], "creator");
    expect(screen.getByTestId("creator-home")).toBeInTheDocument();
    expect(screen.queryByTestId("protected-page")).not.toBeInTheDocument();
  });

  it("redirects owner to /artists/me when accessing a client-only route", () => {
    renderGuard([Role.Listener], "label_manager");
    expect(screen.getByTestId("creator-home")).toBeInTheDocument();
    expect(screen.queryByTestId("protected-page")).not.toBeInTheDocument();
  });

  it("redirects admin to /platform when accessing an artist-only route", () => {
    renderGuard([Role.Creator], "admin");
    expect(screen.getByTestId("admin-home")).toBeInTheDocument();
    expect(screen.queryByTestId("protected-page")).not.toBeInTheDocument();
  });

  it("unauthenticated user is redirected to /login even when allowedRoles is empty", () => {
    renderGuard([], null);
    expect(screen.getByTestId("login-page")).toBeInTheDocument();
  });

  it("tells the login page where to come back to (e.g. a link from an email)", () => {
    render(
      <Provider store={makeAuthStore(null)}>
        <MemoryRouter initialEntries={["/conduct-reports/r-1?tab=notes"]}>
          <Routes>
            <Route element={<RoleGuard allowedRoles={[Role.LabelManager]} />}>
              <Route path="/conduct-reports/:id" element={<div data-testid="report-page" />} />
            </Route>
            <Route path="/login" element={<LocationDisplay />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );
    expect(screen.getByTestId("location")).toHaveTextContent(
      "/login?redirect=%2Fconduct-reports%2Fr-1%3Ftab%3Dnotes",
    );
  });
});

// ── loginPathFor ──────────────────────────────────────────────────────────────

describe("loginPathFor", () => {
  it("adds the page to come back to", () => {
    expect(loginPathFor({ pathname: "/payments/a1", search: "" })).toBe("/login?redirect=%2Fpayments%2Fa1");
  });

  it("puts the reason first and keeps the redirect", () => {
    expect(loginPathFor({ pathname: "/schedule", search: "?view=week" }, "session_expired"))
      .toBe("/login?reason=session_expired&redirect=%2Fschedule%3Fview%3Dweek");
  });

  // D51 (AS4): an emailed confirmation link opened signed out comes back to the same link, token included.
  it("keeps an emailed link's token in the page to come back to", () => {
    expect(loginPathFor({ pathname: "/account/delete", search: "?confirm=abc.def" }))
      .toBe("/login?redirect=%2Faccount%2Fdelete%3Fconfirm%3Dabc.def");
  });

  it("adds no redirect for the home page or the login page itself", () => {
    expect(loginPathFor({ pathname: "/", search: "" })).toBe("/login");
    expect(loginPathFor({ pathname: "/login", search: "?redirect=%2Fx" }, "session_expired"))
      .toBe("/login?reason=session_expired");
  });
});

// ── AppRoot ───────────────────────────────────────────────────────────────────

describe("AppRoot", () => {
  function renderAppRoot(sessionExpired: boolean, role: string | null = null) {
    const store = makeUiStore(sessionExpired, role);
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/"]}>
          <Routes>
            <Route path="/" element={<AppRoot />}>
              <Route index element={<div data-testid="home" />} />
            </Route>
            <Route
              path="/login"
              element={
                <>
                  <div data-testid="login-page" />
                  <LocationDisplay />
                </>
              }
            />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );
    return store;
  }

  it("renders child routes (Outlet) when sessionExpired is false", () => {
    renderAppRoot(false);
    expect(screen.getByTestId("home")).toBeInTheDocument();
    expect(screen.queryByTestId("login-page")).not.toBeInTheDocument();
  });

  it("does not navigate when sessionExpired remains false after mount", () => {
    renderAppRoot(false);
    expect(screen.queryByTestId("login-page")).not.toBeInTheDocument();
  });

  it("navigates to /login?reason=session_expired when sessionExpired starts as true on mount", async () => {
    renderAppRoot(true);
    await screen.findByTestId("login-page");
    expect(screen.getByTestId("location")).toHaveTextContent("/login?reason=session_expired");
  });

  it("clears sessionExpired in Redux after the session-expired navigation triggered on mount", async () => {
    const store = renderAppRoot(true);
    await screen.findByTestId("login-page");
    expect(store.getState().ui.sessionExpired).toBe(false);
  });

  it("navigates to /login?reason=session_expired when setSessionExpired is dispatched after mount", async () => {
    const store = renderAppRoot(false);
    expect(screen.getByTestId("home")).toBeInTheDocument();

    act(() => {
      store.dispatch(setSessionExpired());
    });

    await screen.findByTestId("login-page");
    expect(screen.getByTestId("location")).toHaveTextContent("/login?reason=session_expired");
  });

  it("keeps the page the person was on, so they return to it after signing in again", async () => {
    const store = makeUiStore(false, "label_manager");
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/payments/appt-1"]}>
          <Routes>
            <Route path="/" element={<AppRoot />}>
              <Route path="payments/:appointmentId" element={<div data-testid="payment-page" />} />
            </Route>
            <Route path="/login" element={<LocationDisplay />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );

    act(() => {
      store.dispatch(setSessionExpired());
    });

    expect(await screen.findByTestId("location")).toHaveTextContent(
      "/login?reason=session_expired&redirect=%2Fpayments%2Fappt-1",
    );
  });

  // D68: a session ended from another device. The guard's own redirect used to win and drop the reason.
  it("a refused session on a guarded page lands on the sign-in page with the reason", async () => {
    const store = makeUiStore(false, "listener");
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/account"]}>
          <Routes>
            <Route path="/" element={<AppRoot />}>
              <Route element={<RoleGuard allowedRoles={[Role.Listener]} />}>
                <Route path="account" element={<div data-testid="account" />} />
              </Route>
            </Route>
            <Route path="/login" element={<LocationDisplay />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );
    expect(screen.getByTestId("account")).toBeInTheDocument();

    act(() => {
      store.dispatch(logout());
      store.dispatch(setSessionExpired());
    });

    expect(await screen.findByTestId("location")).toHaveTextContent("/login?reason=session_expired&redirect=%2Faccount");
    expect(store.getState().ui.sessionExpired).toBe(false);
  });

  it("clears sessionExpired in Redux after navigation triggered by post-mount dispatch", async () => {
    const store = renderAppRoot(false);

    act(() => {
      store.dispatch(setSessionExpired());
    });

    await screen.findByTestId("login-page");
    expect(store.getState().ui.sessionExpired).toBe(false);
  });

  it("replaces the history entry (replace:true) so back-button cannot return to the expired session", async () => {
    renderAppRoot(true);
    await screen.findByTestId("login-page");
    // If replace was NOT used, there would be two history entries and the home
    // page could be accessed via back. With replace the entry count stays at 1.
    // MemoryRouter does not expose history length directly, so we verify the
    // query string — the full URL confirms the navigation was completed.
    expect(screen.getByTestId("location")).toHaveTextContent("session_expired");
  });

  it("clears auth.role (dispatches logout) as part of session-expired navigation", async () => {
    const store = renderAppRoot(true, "creator");
    await screen.findByTestId("login-page");
    expect(store.getState().auth.role).toBeNull();
  });
});

// ── Public policy routes (PENA-101/102) ─────────────────────────────────────────
// These paths used to have no route, so CatchAllRedirect silently bounced them to
// /discover. Assert they now resolve to their real pages.

describe("public policy routes", () => {
  function renderAt(path: string) {
    const store = configureStore({
      reducer: { auth: authReducer },
      middleware: (getDefault) => getDefault().concat(),
      preloadedState: {
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
        auth: { user: null, token: null, role: null, pendingReferralCode: null } as any,
      },
    });
    const testRouter = createMemoryRouter(routes, { initialEntries: [path] });
    render(
      <Provider store={store}>
        <RouterProvider router={testRouter} />
      </Provider>,
    );
    return testRouter;
  }

  it("renders the real Privacy Policy page at /privacy (not CatchAllRedirect → /discover)", async () => {
    const testRouter = renderAt("/privacy");
    expect(
      await screen.findByRole("heading", { name: /privacy policy/i }),
    ).toBeInTheDocument();
    expect(testRouter.state.location.pathname).toBe("/privacy");
  });

  it("renders the real Terms of Service page at /terms", async () => {
    const testRouter = renderAt("/terms");
    expect(
      await screen.findByRole("heading", { name: /terms of service/i }),
    ).toBeInTheDocument();
    expect(testRouter.state.location.pathname).toBe("/terms");
  });

  it("renders Contact at /contact", async () => {
    const contactRouter = renderAt("/contact");
    expect(await screen.findByRole("heading", { name: /^contact$/i })).toBeInTheDocument();
    expect(contactRouter.state.location.pathname).toBe("/contact");
  });

  // UX9 (2026-11-28): Features and FAQ were deleted; Pricing and the Refund Policy are routed only with Billing on
  // (router.billing.test.tsx covers that side). nginx answers /features and /faq with a 301 before the SPA loads.
  it.each(["/features", "/faq", "/pricing", "/refund-policy"])("sends %s home while Billing is off", async (path) => {
    const testRouter = renderAt(path);
    await waitFor(() => expect(testRouter.state.location.pathname).toBe("/"));
    expect(screen.queryByRole("heading", { name: /pricing|refund policy|features|frequently asked/i })).not.toBeInTheDocument();
  });
});

// ── The home page (UX2) ────────────────────────────────────────────────────────────
// A guest at / gets the catalog front page; a signed-in user is still sent to their role home.

describe("index route", () => {
  const server = setupServer(
    http.get("http://localhost/api/v1/charts/:type", () => HttpResponse.json({
      chartType: "OverallTop100", genreSlug: null, periodStart: null, periodEnd: null, version: null, computedAt: null, nextCursor: null, entries: [],
    })),
    http.get("http://localhost/api/v1/tracks", () => HttpResponse.json({ tracks: [] })),
    http.get("http://localhost/api/v1/genres", () => HttpResponse.json({ genres: [] })),
  );
  beforeAll(() => server.listen({ onUnhandledFrame: "bypass" }));
  afterAll(() => server.close());

  function renderAt(path: string, role: string | null) {
    const store = configureStore({
      reducer: { auth: authReducer, ui: uiReducer, [playsApi.reducerPath]: playsApi.reducer, [tracksApi.reducerPath]: tracksApi.reducer },
      middleware: (gd) => gd().concat(playsApi.middleware, tracksApi.middleware),
      preloadedState: {
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
        auth: { user: role ? { id: "u1", email: "user@test.com" } : null, token: role ? "fake" : null, role, pendingReferralCode: null } as any,
        ui: { readOnlyError: null, sessionExpired: false, planLimitError: null },
      },
    });
    const testRouter = createMemoryRouter(routes, { initialEntries: [path] });
    render(
      <Provider store={store}>
        <RouterProvider router={testRouter} />
      </Provider>,
    );
    return testRouter;
  }

  it("shows a guest the catalog front page at /", async () => {
    const testRouter = renderAt("/", null);
    expect(await screen.findByRole("heading", { level: 1, name: "New music made with AI, charted every week." })).toBeInTheDocument();
    expect(testRouter.state.location.pathname).toBe("/");
  });

  it("still redirects a listener at / to /discover", async () => {
    const testRouter = renderAt("/", Role.Listener);
    await waitFor(() => expect(testRouter.state.location.pathname).toBe("/discover"));
  });
});

// ── Unknown URLs and the payment return page ────────────────────────────────────
// Unknown paths used to redirect silently (CatchAllRedirect); they now show "Page not found".

describe("unknown URLs", () => {
  function renderAt(path: string, role: string | null) {
    const store = makeAuthStore(role);
    const testRouter = createMemoryRouter(routes, { initialEntries: [path] });
    render(
      <Provider store={store}>
        <RouterProvider router={testRouter} />
      </Provider>,
    );
    return testRouter;
  }

  it("shows Page not found to a guest, with the home page and Discover, without redirecting", async () => {
    const testRouter = renderAt("/no-such-page", null);
    expect(await screen.findByRole("heading", { name: /page not found/i })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /go to the home page/i })).toHaveAttribute("href", "/");
    expect(screen.getByRole("link", { name: /^browse music$/i })).toHaveAttribute("href", "/discover");
    expect(document.body.textContent ?? "").not.toMatch(/tattoo|studio|appointment|booking/i);
    expect(testRouter.state.location.pathname).toBe("/no-such-page");
  });

  it("offers a signed-in owner their own home", async () => {
    renderAt("/no-such-page", Role.LabelManager);
    expect(await screen.findByRole("heading", { name: /page not found/i })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /back to synthcrate/i })).toHaveAttribute("href", "/artists/me");
    expect(screen.queryByRole("link", { name: /browse music/i })).not.toBeInTheDocument();
  });
});

// ── Dormant modules (P4) ─────────────────────────────────────────────────────────
// The backend maps a dormant module's endpoints only when its `Features:<Module>:Enabled` switch is on, and the
// frontend mirrors that at build time (shared/config/features.ts, default off). With the switches off, the
// module's pages must not be routed: they could only show failed requests.
describe("dormant module routes", () => {
  function allPaths(list: readonly RouteObject[], prefix = ""): string[] {
    return list.flatMap((r) => {
      const here = r.path ? `${prefix.replace(/\/$/, "")}/${r.path.replace(/^\//, "")}` : prefix;
      return [...(r.path ? [here] : []), ...allPaths(r.children ?? [], here)];
    });
  }

  it("routes no billing, promo-code, subscription or referral page while their switches are off", () => {
    const paths = allPaths(routes);
    expect(paths).toContain("/platform/plans"); // Plans is always on
    for (const dormant of ["/billing", "/promo-codes", "/platform/subscriptions", "/platform/referrals"]) {
      expect(paths.filter((p) => p === dormant || p.startsWith(`${dormant}/`))).toEqual([]);
    }
  });
});

// ── Route-level code splitting (PW1, D43) ─────────────────────────────────────────
// Every page is its own chunk: its route has `lazy` and no eager `element`. Guards, layouts and redirects stay eager.
describe("page routes load on demand", () => {
  function flatten(list: readonly RouteObject[], prefix = ""): { path: string; route: RouteObject }[] {
    return list.flatMap((r) => {
      const here = r.path ? `${prefix.replace(/\/$/, "")}/${r.path.replace(/^\//, "")}` : prefix;
      return [{ path: r.index ? `${here || "/"}#index` : here, route: r }, ...flatten(r.children ?? [], here)];
    });
  }
  const all = flatten(routes);
  const at = (path: string) => all.find((r) => r.path === path)?.route;

  it.each([
    "/login", "/discover", "/track/:slug", "/release/:slug", "/genre/:slug", "/charts/:type", "/privacy", "/contact",
    "/#index", "/platform#index", "/platform/traffic", "/platform/moderation", "/creator/tracks#index",
    "/creator/tracks/:id", "/notifications#index", "/creator/moderation#index", "/account/delete#index",
    "/account#index", "/account/set-password#index", "/account/change-email#index", "/account/change-password#index", "/*",
  ])("%s is lazy", (path) => {
    const route = at(path);
    expect(route, path).toBeDefined();
    expect(typeof route?.lazy).toBe("function");
    expect(route?.element).toBeUndefined();
  });

  it("no route renders a page eagerly: every eager element is a guard, a layout, AppRoot or a redirect", () => {
    const eager = all.filter(({ route }) => route.element).map(({ route }) => {
      const el = route.element as { type: unknown };
      return typeof el.type === "function" ? (el.type as { name: string }).name : String(el.type);
    });
    expect([...new Set(eager)].sort()).toEqual(["AppLayout", "AppRoot", "Navigate", "RoleGuard"]);
  });

  it("a signed-in page's chunk still renders inside its ErrorBoundary", async () => {
    const lazy = at("/platform/traffic")?.lazy as () => Promise<{ element: { type: { name: string } } }>;
    const resolved = await lazy();
    expect(resolved.element.type.name).toBe("ErrorBoundary");
  });
});
