import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { seoApi } from "@/features/seo/seoApi";
import { PublicCreatorPage } from "@/features/public/components/PublicCreatorPage";

const API = "http://localhost/api/v1";
const CREATOR = {
  id: "a1", name: "Ana Kola", slug: "ana", bio: "Synthwave from Tirana.", profileImageUrl: null, headerImageUrl: null,
  socialLinks: [{ platform: "YouTube", handle: "anakola", isVerified: true, profileUrl: "https://www.youtube.com/@anakola" }],
  tracks: [
    { id: "t2", title: "Glass Rain", slug: "glass-rain", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Udio" },
    { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno" },
  ],
  releases: [
    { id: "r2", title: "Glass Rain", slug: "glass-rain-single", publishedAt: "2026-11-27T00:00:00Z", trackCount: 1 },
    { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", publishedAt: "2025-06-01T00:00:00Z", trackCount: 3 },
  ],
};

let requested: string[] = [];
let failOnce = false;
const server = setupServer(
  http.get(`${API}/public/seo/:type/:slug`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/creators/ana`, () => {
    if (failOnce) { failOnce = false; return HttpResponse.json({ message: "boom" }, { status: 500 }); }
    return HttpResponse.json(CREATOR);
  }),
  http.get(`${API}/creators/quiet`, () => HttpResponse.json({ ...CREATOR, name: "Quiet One", slug: "quiet", bio: null, socialLinks: [], tracks: [], releases: [] })),
  http.get(`${API}/creators/gone`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/creators/banner`, () => HttpResponse.json({
    ...CREATOR, slug: "banner", profileImageUrl: "https://cdn.test/p.jpg", headerImageUrl: "https://cdn.test/h.jpg",
  })),
);
server.events.on("request:start", ({ request }) => { requested.push(`${request.method} ${request.url}`); });

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); requested = []; failOnce = false; });
afterAll(() => server.close());

function renderAt(slug: string) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer, [seoApi.reducerPath]: seoApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware, seoApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[`/artist/${slug}`]}>
        <Routes><Route path="/artist/:slug" element={<PublicCreatorPage />} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("PublicCreatorPage (UX3: the music creator page)", () => {
  // D16 P5: the header image is a decorative 4:1 banner above the header; nothing is drawn without one.
  it("shows the header image as a decorative banner, with the photo and bio still there", async () => {
    renderAt("banner");
    expect(await screen.findByRole("heading", { level: 1, name: "Ana Kola" })).toBeInTheDocument();
    const banner = screen.getByTestId("creator-header-image");
    expect(banner).toHaveAttribute("src", "https://cdn.test/h.jpg");
    expect(banner).toHaveAttribute("alt", "");
    expect(banner).toHaveClass("aspect-[4/1]");
    expect(screen.getByRole("img", { name: "Ana Kola" })).toHaveAttribute("src", "https://cdn.test/p.jpg");
    expect(screen.getByText("Synthwave from Tirana.")).toBeInTheDocument();
  });

  it("draws no banner and no empty box without a header image", async () => {
    renderAt("ana");
    await screen.findByRole("heading", { level: 1, name: "Ana Kola" });
    expect(screen.queryByTestId("creator-header-image")).not.toBeInTheDocument();
  });

  it("shows loading first", () => {
    renderAt("ana");
    expect(screen.getByRole("status")).toHaveTextContent(/loading the creator/i);
  });

  it("shows the creator's tracks, releases, bio and social links", async () => {
    renderAt("ana");
    expect(await screen.findByRole("heading", { level: 1, name: "Ana Kola" })).toBeInTheDocument();
    expect(screen.getByText("Synthwave from Tirana.")).toBeInTheDocument();

    const tracks = screen.getByRole("list", { name: "Tracks by Ana Kola" });
    const trackLinks = within(tracks).getAllByRole("link");
    expect(trackLinks.map((a) => a.textContent)).toEqual(["Glass Rain", "Night Drive"]);
    expect(trackLinks[1]).toHaveAttribute("href", "/track/night-drive");
    expect(within(tracks).getByRole("button", { name: "How Night Drive was made" })).toBeInTheDocument();
    // The creator's own page doesn't repeat their name on every row (D24).
    expect(within(tracks).queryByRole("link", { name: "Ana Kola" })).not.toBeInTheDocument();

    const releases = screen.getByRole("list", { name: "Releases by Ana Kola" });
    expect(within(releases).getByRole("link", { name: "Night Drive EP" })).toHaveAttribute("href", "/release/night-drive-ep");
    expect(within(releases).getByText(/2025 · 3 tracks/)).toBeInTheDocument();
    expect(within(releases).getByText(/2026 · 1 track$/)).toBeInTheDocument();

    const social = screen.getByRole("link", { name: /YouTube.*@anakola/ });
    expect(social).toHaveAttribute("href", "https://www.youtube.com/@anakola");
    expect(within(social).getByText("Verified")).toBeInTheDocument();
  });

  it("WCAG 2.5.3: a social link's accessible name is its visible text (platform label and @handle)", async () => {
    renderAt("ana");
    const list = await screen.findByRole("list", { name: "Social accounts" });
    const social = within(list).getByRole("link");
    expect(social).not.toHaveAttribute("aria-label");
    expect(social).toHaveAccessibleName(expect.stringContaining("YouTube"));
    expect(social).toHaveAccessibleName(expect.stringContaining("@anakola"));
  });

  it("shows the empty state and hides Releases when the creator has published nothing", async () => {
    renderAt("quiet");
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.getByText("Quiet One hasn't published any tracks yet.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Releases" })).not.toBeInTheDocument();
    expect(screen.queryByRole("list", { name: "Social accounts" })).not.toBeInTheDocument();
  });

  it("says not found for a creator who isn't public, with a way to the charts", async () => {
    renderAt("gone");
    expect(await screen.findByRole("heading", { name: "Creator not found" })).toBeInTheDocument();
    expect(screen.getByText("The page may have moved, or the creator's profile isn't public.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Browse the charts" })).toHaveAttribute("href", "/charts/top-100");
    expect(screen.queryByRole("button", { name: "Try again" })).not.toBeInTheDocument();
  });

  it("offers Try again on any other error, and recovers", async () => {
    failOnce = true;
    renderAt("ana");
    expect(await screen.findByRole("heading", { name: "Something went wrong" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Ana Kola" })).toBeInTheDocument();
  });

  it("renders inside the public catalog layout, has no portfolio, review or tattoo copy, and counts no views", async () => {
    const { container } = renderAt("ana");
    await screen.findByRole("heading", { level: 1, name: "Ana Kola" });
    // UX7: the palette comes from AppThemeScope in main.tsx; the layout itself sets no data-theme.
    expect(container.querySelectorAll("[data-theme]")).toHaveLength(0);
    expect(container.querySelector("main#main-content")).not.toBeNull();
    expect(container.textContent ?? "").not.toMatch(/tattoo|portfolio|review/i);
    expect(requested.some((r) => r.includes("/view"))).toBe(false);
    expect(requested.filter((r) => r.startsWith("POST"))).toEqual([]);
  });
});
