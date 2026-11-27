import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Routes, Route, useSearchParams } from "react-router-dom";
import { Provider }     from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer    from "@/features/auth/authSlice";
import { publicApi }  from "@/features/public/publicApi";
import { savedImagesApi } from "@/features/public/savedImagesApi";
import { DiscoverPage } from "@/features/public/components/DiscoverPage";

// ── Helpers ────────────────────────────────────────────────────────────────

function makeStore() {
  return configureStore({
    reducer: {
      auth: authReducer,
      [publicApi.reducerPath]:      publicApi.reducer,
      [savedImagesApi.reducerPath]: savedImagesApi.reducer,
    },
    middleware: (gd) => gd().concat(publicApi.middleware, savedImagesApi.middleware),
  });
}

function renderPage() {
  render(
    <Provider store={makeStore()}>
      <MemoryRouter>
        <DiscoverPage />
      </MemoryRouter>
    </Provider>,
  );
}

function makeAuthStore() {
  return configureStore({
    reducer: {
      auth: authReducer,
      [publicApi.reducerPath]:      publicApi.reducer,
      [savedImagesApi.reducerPath]: savedImagesApi.reducer,
    },
    middleware: (gd) => gd().concat(publicApi.middleware, savedImagesApi.middleware),
    preloadedState: {
      auth: {
        user:                { id: "u-1", email: "phi@test.com", name: "Phi" },
        token:               "fake-jwt-token",
        refreshToken:        null,
        role:                "label_manager" as const,
        pendingReferralCode: null, impersonation: null,
      },
    },
  });
}

function CurrentSearch({ onRender }: { onRender: (s: string) => void }) {
  const [params] = useSearchParams();
  onRender(params.toString());
  return null;
}

function renderPageAt(initialPath: string, onSearchChange: (s: string) => void) {
  render(
    <Provider store={makeStore()}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route
            path="/discover"
            element={<><DiscoverPage /><CurrentSearch onRender={onSearchChange} /></>}
          />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

function renderLoggedInPage() {
  render(
    <Provider store={makeAuthStore()}>
      <MemoryRouter>
        <DiscoverPage />
      </MemoryRouter>
    </Provider>,
  );
}

// Stub navigator.geolocation — simulate denied permission by default
Object.defineProperty(navigator, "geolocation", {
  value: {
    getCurrentPosition: vi.fn().mockImplementation((_success: unknown, error: ((e: unknown) => void) | undefined) => {
      if (error) error({ code: 1, message: "User denied geolocation" });
    }),
  },
  configurable: true,
});

// ── MSW ───────────────────────────────────────────────────────────────────

const server = setupServer(
  // Portfolio feed returns empty by default in DiscoverPage tests
  http.get("http://localhost/api/v1/public/portfolio/feed", () =>
    HttpResponse.json([]),
  ),
  // PortfolioFeed calls saved-images/ids when the user is logged in.
  // In these tests auth.token is null, so skip=true, but handler avoids unhandled warnings.
  http.get("http://localhost/api/v1/saved-images/ids", () =>
    HttpResponse.json([]),
  ),
);

beforeAll(() => server.listen({ onUnhandledRequest: "warn" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

// ── Tests ──────────────────────────────────────────────────────────────────

describe("DiscoverPage", () => {
  // The Studios tab, the map and studio registration went with the tattoo studio (extraction, 2026-11-25).
  it("renders the portfolio tab and no Studios tab", () => {
    renderPage();
    expect(screen.getByRole("tab", { name: /portfolio/i })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /studios/i })).not.toBeInTheDocument();
  });

  it("links to no removed surface: no Map, no studio registration", () => {
    renderPage();
    const texts = Array.from(document.querySelectorAll("a")).map((a) => a.textContent?.trim() ?? "");
    expect(texts.some((t) => /^map$/i.test(t))).toBe(false);
    expect(texts.some((t) => /register (your )?studio/i.test(t))).toBe(false);
    expect(document.querySelector('a[href="/map"]')).toBeNull();
  });

  it("opens on the Portfolio tab even when an old link carries ?tab=studios", () => {
    renderPageAt("/discover?tab=studios", () => {});
    expect(screen.getByRole("tab", { name: /portfolio/i })).toHaveAttribute("aria-selected", "true");
  });

  it("renders 'Sign in' nav link when unauthenticated", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /^sign in$/i })).toBeInTheDocument();
  });

  it("does NOT render a PenLine icon inside the image placeholder area", () => {
    renderPage();
    const penLineElements = document.querySelectorAll("[data-lucide='pen-line']");
    expect(penLineElements).toHaveLength(0);
  });

  // The template searched a city (OpenStreetMap Nominatim) and the browser's location to show nearby work; the feed
  // has no location filter since the studios went (P2), so the page neither asks for nor looks up a location.
  it("offers no location search and never asks for the visitor's location", () => {
    const getCurrentPosition = vi.fn();
    Object.defineProperty(navigator, "geolocation", { configurable: true, value: { getCurrentPosition } });
    renderPage();
    expect(screen.queryByPlaceholderText(/find artists in a city/i)).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /use my location/i })).not.toBeInTheDocument();
    expect(getCurrentPosition).not.toHaveBeenCalled();
  });

  it("portfolio tab is active by default (aria-selected=true)", () => {
    renderPage();
    const portfolioTab = screen.getByRole("tab", { name: /portfolio/i });
    expect(portfolioTab).toHaveAttribute("aria-selected", "true");
    expect(portfolioTab.className).toMatch(/border-violet/);
  });

  it("switching back to Portfolio tab removes the tab param from the URL", async () => {
    const user = userEvent.setup();
    let search = "";
    renderPageAt("/discover?tab=studios", (s) => { search = s; });
    await user.click(screen.getByRole("tab", { name: /portfolio/i }));
    expect(search).toBe("");
  });

  it("shows the value-prop strip to logged-out visitors", async () => {
    renderPage();
    // The value-prop strip (above tabs) should be present since token is null
    const strip = screen.getByText(/discover creators and their work/i);
    expect(strip).toBeInTheDocument();
  });

  it("footer renders copyright notice", () => {
    renderPage();
    expect(screen.getByText(/© \d{4} SynthCrate/i)).toBeInTheDocument();
  });

  it("portfolio skeleton renders while portfolio feed is loading", () => {
    renderPage();
    // Default tab is Portfolio; feed starts loading immediately
    expect(screen.getByLabelText("Loading portfolio")).toBeInTheDocument();
  });

  // ── Keyword search ("What" field) ─────────────────────────────────────────

  it("keyword input renders on the Portfolio tab with its accessible label", () => {
    renderPage();
    expect(
      screen.getByLabelText(/search styles or creator names/i),
    ).toBeInTheDocument();
  });

  it("typing a keyword sends a debounced search param in the feed request", async () => {
    let capturedUrl = "";
    server.use(
      http.get("http://localhost/api/v1/public/portfolio/feed", ({ request }) => {
        capturedUrl = request.url;
        return HttpResponse.json([]);
      }),
    );
    const user = userEvent.setup();
    renderPage();

    const input = screen.getByLabelText(/search styles or creator names/i);
    await user.type(input, "dragon");

    await waitFor(() => expect(capturedUrl).toContain("search=dragon"), { timeout: 3000 });
  }, 10000);

  // ── Tab switching ───────────────────────────────────────────────────────

  it("defaults to Portfolio tab", () => {
    renderPage();
    const portfolioTab = screen.getByRole("tab", { name: /portfolio/i });
    expect(portfolioTab).toHaveAttribute("aria-selected", "true");
  });

});

describe("DiscoverPage — authenticated nav", () => {
  it("shows avatar button and hides 'Sign in' when authenticated", () => {
    renderLoggedInPage();
    expect(screen.getByRole("button", { name: /account menu/i })).toBeInTheDocument();
    const header = document.querySelector("header")!;
    const navSignIn = Array.from(header.querySelectorAll("a")).find((a) =>
      /^sign in$/i.test(a.textContent?.trim() ?? "")
    );
    expect(navSignIn).toBeUndefined();
  });

  it("shows avatar initials derived from user name", () => {
    renderLoggedInPage();
    const avatarBtn = screen.getByRole("button", { name: /account menu/i });
    expect(avatarBtn.textContent).toBe("P");
  });

  it("opens account dropdown when avatar button is clicked", async () => {
    const user = userEvent.setup();
    renderLoggedInPage();
    await user.click(screen.getByRole("button", { name: /account menu/i }));
    expect(screen.getByRole("menu", { name: /account options/i })).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: /dashboard/i })).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: /sign out/i })).toBeInTheDocument();
  });

  it("footer does not contain a circular 'Discover' link (unauthenticated)", () => {
    renderPage();
    const footer = document.querySelector("footer")!;
    const links  = Array.from(footer.querySelectorAll("a")).map((a) => a.textContent?.trim());
    expect(links).not.toContain("Discover");
  });

  it("avatar button has aria-expanded=false when dropdown is closed", () => {
    renderLoggedInPage();
    const btn = screen.getByRole("button", { name: /account menu/i });
    expect(btn).toHaveAttribute("aria-expanded", "false");
  });

  it("avatar button has aria-expanded=true when dropdown is open", async () => {
    const user = userEvent.setup();
    renderLoggedInPage();
    await user.click(screen.getByRole("button", { name: /account menu/i }));
    expect(screen.getByRole("button", { name: /account menu/i }))
      .toHaveAttribute("aria-expanded", "true");
  });
});
