import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { playsApi } from "@/features/plays/playsApi";
import { tracksApi } from "@/features/tracks/tracksApi";
import { HomePage } from "@/features/public/components/HomePage";

const API = "http://localhost/api/v1";
const track = (id: string, title: string, creatorSlug: string | null = "ana") => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug, generatorName: "Suno",
});
type Entry = { rank: number; previousRank: number | null; track: ReturnType<typeof track> };
const chart = (chartType: string, entries: Entry[]) => ({
  chartType, genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 1, computedAt: "2026-11-25T03:15:00Z",
  nextCursor: null, entries,
});
const TOP = chart("OverallTop100", [{ rank: 1, previousRank: null, track: track("t1", "Night Drive") }]);
const HYPE = chart("Hype", [{ rank: 1, previousRank: null, track: track("t2", "Glass Rain") }]);
const PICKS = chart("StaffPicks", [{ rank: 1, previousRank: null, track: track("t3", "Low Tide", null) }]);
const LATEST = { tracks: [track("t4", "Fresh One")], page: 1, pageSize: 12, totalCount: 1 };
const GENRES = { genres: [{ id: "g1", name: "Synthwave", slug: "synthwave" }] };

let requested: string[] = [];
const server = setupServer(
  http.get(`${API}/charts/top-100`, () => HttpResponse.json(TOP)),
  http.get(`${API}/charts/hype`, () => HttpResponse.json(HYPE)),
  http.get(`${API}/charts/staff-picks`, () => HttpResponse.json(PICKS)),
  http.get(`${API}/tracks`, () => HttpResponse.json(LATEST)),
  http.get(`${API}/genres`, () => HttpResponse.json(GENRES)),
);
server.events.on("request:start", ({ request }) => { requested.push(request.url); });

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); requested = []; });
afterAll(() => server.close());

function renderHome() {
  const store = configureStore({
    reducer: { auth: authReducer, [playsApi.reducerPath]: playsApi.reducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(playsApi.middleware, tracksApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter><HomePage /></MemoryRouter>
    </Provider>,
  );
}

function section(name: string): HTMLElement {
  return screen.getByRole("region", { name });
}

describe("HomePage (UX2: the catalog front page)", () => {
  it("shows a loading state in every section first", () => {
    server.use(http.get(`${API}/*`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderHome();
    for (const name of ["Top 10 this week", "Hype 10", "Staff picks", "New tracks", "Genres"]) {
      expect(within(section(name)).getByRole("status")).toHaveTextContent(/loading/i);
    }
  });

  it("lists each section with links to the track, the creator, the full chart and the genre", async () => {
    renderHome();
    expect(await screen.findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    const top = section("Top 10 this week");
    expect(within(top).getByRole("link", { name: "Ana Kola" })).toHaveAttribute("href", "/artist/ana");
    // D24: the generator is behind each row's provenance icon.
    expect(within(top).getByRole("button", { name: "How Night Drive was made" })).toBeInTheDocument();
    expect(within(top).getByRole("link", { name: "View the Top 100" })).toHaveAttribute("href", "/charts/top-100");
    expect(within(section("Hype 10")).getByRole("link", { name: "View Hype" })).toHaveAttribute("href", "/charts/hype");
    const picks = section("Staff picks");
    expect(await within(picks).findByRole("link", { name: "Low Tide" })).toBeInTheDocument();
    expect(within(picks).queryByRole("link", { name: "Ana Kola" })).not.toBeInTheDocument(); // no public creator page
    expect(within(picks).getByRole("link", { name: "View all staff picks" })).toHaveAttribute("href", "/charts/staff-picks");
    expect(await within(section("New tracks")).findByRole("link", { name: "Fresh One" })).toHaveAttribute("href", "/track/fresh-one");
    expect(await within(section("Genres")).findByRole("link", { name: "Synthwave" })).toHaveAttribute("href", "/genre/synthwave");
    expect(requested.some((u) => u.includes("/charts/top-100?limit=10"))).toBe(true);
    expect(requested.some((u) => u.includes("/tracks?page=1&pageSize=12"))).toBe(true);
  });

  it("shows one section's error with a retry while the others still render", async () => {
    let fail = true;
    server.use(http.get(`${API}/charts/hype`, () => (fail ? HttpResponse.json({ message: "boom" }, { status: 500 }) : HttpResponse.json(HYPE))));
    renderHome();
    const hype = section("Hype 10");
    expect(await within(hype).findByRole("alert")).toHaveTextContent(/could not be loaded/i);
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Fresh One" })).toBeInTheDocument();
    fail = false;
    await userEvent.click(within(hype).getByRole("button", { name: "Try again" }));
    expect(await within(hype).findByRole("link", { name: "Glass Rain" })).toBeInTheDocument();
  });

  it("shows one empty state, with a link to upload, when every list is empty", async () => {
    server.use(
      http.get(`${API}/charts/top-100`, () => HttpResponse.json(chart("OverallTop100", []))),
      http.get(`${API}/charts/hype`, () => HttpResponse.json(chart("Hype", []))),
      http.get(`${API}/charts/staff-picks`, () => HttpResponse.json(chart("StaffPicks", []))),
      http.get(`${API}/tracks`, () => HttpResponse.json({ tracks: [], page: 1, pageSize: 12, totalCount: 0 })),
      http.get(`${API}/genres`, () => HttpResponse.json({ genres: [] })),
    );
    renderHome();
    expect(await screen.findByText("No music yet")).toBeInTheDocument();
    expect(screen.getByText("New tracks appear here as creators publish them.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Upload your music" })).toHaveAttribute("href", "/creator-register");
    expect(screen.queryByRole("region", { name: "Top 10 this week" })).not.toBeInTheDocument();
  });

  it("hides the Genres section when no genre meets the threshold", async () => {
    server.use(http.get(`${API}/genres`, () => HttpResponse.json({ genres: [] })));
    renderHome();
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    await screen.findByRole("link", { name: "Fresh One" });
    expect(screen.queryByRole("region", { name: "Genres" })).not.toBeInTheDocument();
  });

  it("has no tattoo or studio copy, and no links to the unpublished marketing pages (UX9)", async () => {
    const { container } = renderHome();
    await screen.findByRole("link", { name: "Fresh One" });
    expect(container.textContent ?? "").not.toMatch(/tattoo|studio/i);
    const hrefs = screen.getAllByRole("link").map((a) => a.getAttribute("href"));
    for (const path of ["/features", "/pricing", "/faq"]) expect(hrefs).not.toContain(path);
    expect(screen.queryByRole("navigation", { name: "Explore" })).not.toBeInTheDocument();
  });

  it("renders inside the public catalog layout, with the header, the footer's policy links once, and the neutral lede", async () => {
    const errorSpy = vi.spyOn(console, "error").mockImplementation(() => {});
    const { container } = renderHome();
    await screen.findByRole("link", { name: "Fresh One" });
    // UX7: the palette comes from AppThemeScope in main.tsx; the layout itself sets no data-theme.
    expect(container.querySelectorAll("[data-theme]")).toHaveLength(0);
    expect(container.querySelector("main#main-content")).not.toBeNull();
    expect(screen.getByRole("banner", { name: "Site header" })).toBeInTheDocument();
    expect(screen.getByRole("contentinfo")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "SynthCrate" })).toBeInTheDocument();
    expect(screen.getByText("New music made with AI, charted every week. Every track shows how it was made.")).toBeInTheDocument();
    // Found 2026-09-27: Home once repeated the footer's policy links in its body.
    expect(screen.getAllByRole("link", { name: "Privacy Policy" })).toHaveLength(1);
    expect(screen.getAllByRole("link", { name: "Terms of Service" })).toHaveLength(1);
    expect(errorSpy).not.toHaveBeenCalled();
    errorSpy.mockRestore();
  });
});
