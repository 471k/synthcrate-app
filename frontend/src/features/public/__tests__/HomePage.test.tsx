import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { act, render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import playerReducer, { paused, playbackStarted, playRequested } from "@/features/player/playerSlice";
import { toQueueTrack } from "@/features/player/queue";
import { playsApi } from "@/features/plays/playsApi";
import { tracksApi } from "@/features/tracks/tracksApi";
import { HomePage } from "@/features/public/components/HomePage";

const API = "http://localhost/api/v1";
interface Row {
  id: string; title: string; slug: string; creatorName: string; creatorSlug: string | null; generatorName: string;
  genreName?: string | null; genreSlug?: string | null; durationMs?: number | null; partOrigins?: string | null; hasPreview?: boolean;
}
const track = (id: string, title: string, creatorSlug: string | null = "ana", extra: Partial<Row> = {}): Row => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug, generatorName: "Suno", ...extra,
});
const FULL = { genreName: "Synthwave", genreSlug: "synthwave", durationMs: 245_000, partOrigins: "AHSNH", hasPreview: true };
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
    reducer: { auth: authReducer, player: playerReducer, [playsApi.reducerPath]: playsApi.reducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(playsApi.middleware, tracksApi.middleware),
  });
  return {
    store,
    ...render(
      <Provider store={store}>
        <MemoryRouter><HomePage /></MemoryRouter>
      </Provider>,
    ),
  };
}

function section(name: string): HTMLElement {
  return screen.getByRole("region", { name });
}

describe("HomePage (UX2: the catalog front page)", () => {
  it("shows a loading state in every section first", async () => {
    server.use(http.get(`${API}/*`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderHome();
    for (const name of ["Top 10 this week", "Hype 10", "Staff picks", "New tracks", "Genres"]) {
      expect(within(section(name)).getByRole("status")).toHaveTextContent(/loading/i);
    }
    // They start a moment later: waited for here, so they aren't counted as the next test's.
    await waitFor(() => expect(requested).toHaveLength(5));
  });

  it("lists each section with links to the track, the creator, the full chart and the genre", async () => {
    renderHome();
    const top = section("Top 10 this week");
    expect(await within(top).findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    expect(within(top).getByRole("link", { name: "Ana Kola" })).toHaveAttribute("href", "/artist/ana");
    // D24, D64: the generator is behind each row's provenance button, which the track's lines are drawn on.
    expect(within(top).getByRole("button", { name: "How Night Drive was made" })).toBeInTheDocument();
    expect(within(top).getByRole("link", { name: "View the Top 100" })).toHaveAttribute("href", "/charts/top-100");
    expect(within(section("Hype 10")).getByRole("link", { name: "View Hype" })).toHaveAttribute("href", "/charts/hype");
    const picks = section("Staff picks");
    expect(await within(picks).findByRole("link", { name: "Low Tide" })).toBeInTheDocument();
    expect(within(picks).queryByRole("link", { name: "Ana Kola" })).not.toBeInTheDocument(); // no public creator page
    expect(within(picks).getByRole("link", { name: "View all staff picks" })).toHaveAttribute("href", "/charts/staff-picks");
    expect(await within(section("New tracks")).findByRole("link", { name: "Fresh One" })).toHaveAttribute("href", "/track/fresh-one");
    expect(within(section("New tracks")).getByRole("link", { name: "Discover all tracks" })).toHaveAttribute("href", "/discover");
    expect(await within(section("Genres")).findByRole("link", { name: "Synthwave" })).toHaveAttribute("href", "/genre/synthwave");
    expect(requested.some((u) => u.includes("/charts/top-100?limit=10"))).toBe(true);
    expect(requested.some((u) => u.includes("/tracks?page=1&pageSize=12"))).toBe(true);
    // PD159: the featured track comes from these five reads; it asks for nothing itself.
    expect(new Set(requested.map((u) => new URL(u).pathname))).toEqual(new Set([
      "/api/v1/charts/top-100", "/api/v1/charts/hype", "/api/v1/charts/staff-picks", "/api/v1/tracks", "/api/v1/genres"]));
    expect(requested).toHaveLength(5);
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
    for (const name of ["Top 10 this week", "How it was made", "Upload your music"]) {
      expect(screen.queryByRole("region", { name })).not.toBeInTheDocument();
    }
    expect(screen.queryByTestId("record-art")).not.toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 1 })).toHaveLength(1);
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

  it("renders inside the public catalog layout, with the header, the footer's policy links once, and the headline", async () => {
    const errorSpy = vi.spyOn(console, "error").mockImplementation(() => {});
    const { container } = renderHome();
    await screen.findByRole("link", { name: "Fresh One" });
    expect(container.querySelector("main#main-content")).not.toBeNull();
    expect(screen.getByRole("banner", { name: "Site header" })).toBeInTheDocument();
    expect(screen.getByRole("contentinfo")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "New music made with AI, charted every week." })).toBeInTheDocument();
    // Found 2026-09-27: Home once repeated the footer's policy links in its body.
    expect(screen.getAllByRole("link", { name: "Privacy Policy" })).toHaveLength(1);
    expect(screen.getAllByRole("link", { name: "Terms of Service" })).toHaveLength(1);
    expect(errorSpy).not.toHaveBeenCalled();
    errorSpy.mockRestore();
  });
});

describe("HomePage: the featured track (D64, PD158, PD159)", () => {
  const featured = () => screen.findByRole("region", { name: "Night Drive" });
  const topWith = (extra: Partial<Row>, creatorSlug: string | null = "ana") => {
    server.use(http.get(`${API}/charts/top-100`, () => HttpResponse.json(
      chart("OverallTop100", [{ rank: 2, previousRank: 1, track: track("t9", "Second Best", "ana", { hasPreview: true }) },
        { rank: 1, previousRank: null, track: track("t1", "Night Drive", creatorSlug, extra) }]))));
  };

  it("shows this week's No. 1 with its creator, genre, length, play button and page", async () => {
    topWith(FULL);
    renderHome();
    const hero = within(await featured());
    expect(hero.getByText("No. 1 this week")).toBeInTheDocument();
    expect(hero.getByRole("heading", { level: 2, name: "Night Drive" })).toBeInTheDocument();
    expect(hero.getByTestId("featured-facts")).toHaveTextContent("Ana Kola, Synthwave, 4:05");
    expect(hero.getByRole("link", { name: "Ana Kola" })).toHaveAttribute("href", "/artist/ana");
    expect(hero.getByRole("link", { name: "Synthwave" })).toHaveAttribute("href", "/genre/synthwave");
    expect(hero.getByRole("button", { name: "Play Night Drive by Ana Kola" })).toBeInTheDocument();
    expect(hero.getByRole("link", { name: "Open track: Night Drive" })).toHaveAttribute("href", "/track/night-drive");
  });

  it("plays the No. 1 in the Top 10, and a staff pick alone", async () => {
    topWith(FULL);
    const { store, unmount } = renderHome();
    await userEvent.click(within(await featured()).getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    expect(store.getState().player.queue.map((t) => t.id)).toEqual(["t9", "t1"]);
    expect(store.getState().player.index).toBe(1);
    unmount();

    server.use(
      http.get(`${API}/charts/top-100`, () => HttpResponse.json(chart("OverallTop100", []))),
      http.get(`${API}/charts/staff-picks`, () => HttpResponse.json(chart("StaffPicks", [
        { rank: 1, previousRank: null, track: track("t1", "Night Drive", "ana", FULL) },
        { rank: 2, previousRank: null, track: track("t5", "Other Pick", "ana", FULL) }]))),
    );
    const second = renderHome();
    const hero = within(await featured());
    expect(hero.getByText("Staff pick")).toBeInTheDocument();
    await userEvent.click(hero.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    expect(second.store.getState().player.queue.map((t) => t.id)).toEqual(["t1"]);
  });

  it("falls back to the newest track when there is no No. 1 and the staff picks fail", async () => {
    server.use(
      http.get(`${API}/charts/top-100`, () => HttpResponse.json(chart("OverallTop100", [{ rank: 2, previousRank: 1, track: track("t9", "Second Best") }]))),
      http.get(`${API}/charts/staff-picks`, () => HttpResponse.json({ message: "boom" }, { status: 500 })),
    );
    renderHome();
    const hero = within(await screen.findByRole("region", { name: "Fresh One" }));
    expect(hero.getByText("New")).toBeInTheDocument();
  });

  it("leaves out what the track doesn't have, with its comma: no preview, no lines, no genre page, no creator page", async () => {
    topWith({ genreName: "Synthwave", genreSlug: null, durationMs: null, partOrigins: "??", hasPreview: false }, null);
    renderHome();
    const hero = within(await featured());
    expect(hero.getByTestId("featured-facts")).toHaveTextContent(/^Ana Kola, Synthwave$/);
    expect(hero.queryByRole("button")).not.toBeInTheDocument();
    expect(hero.getAllByRole("link")).toHaveLength(1); // "Open track"
    expect(screen.queryByRole("region", { name: "How it was made" })).not.toBeInTheDocument();
  });

  it("says how each of its five parts was made, in words, and links to what the parts are", async () => {
    topWith(FULL);
    renderHome();
    await featured();
    const made = within(screen.getByRole("region", { name: "How it was made" }));
    expect(made.getAllByRole("listitem").map((li) => li.textContent)).toEqual([
      "CompositionMade by AI", "LyricsMade by a person", "VocalsAI-assisted", "InstrumentsNone", "Mixing and masteringMade by a person"]);
    for (const line of made.getAllByTestId("provenance-line")) expect(line).toHaveAttribute("aria-hidden", "true");
    expect(made.getByRole("link", { name: "What the five parts are" })).toHaveAttribute("href", "/user-manual/index.html#listener-ai-labels");
  });

  it("never swaps: it waits for the chart, and keeps its track when a failed chart is read again", async () => {
    let answer: (() => void) | undefined;
    const held = new Promise<void>((resolve) => { answer = resolve; });
    let fail = true;
    server.use(http.get(`${API}/charts/top-100`, async () => {
      if (fail) { await held; return HttpResponse.json({ message: "boom" }, { status: 500 }); }
      return HttpResponse.json(TOP);
    }));
    renderHome();
    // Everything else has answered; the first screen still waits.
    await within(section("Staff picks")).findByRole("link", { name: "Low Tide" });
    await within(section("New tracks")).findByRole("link", { name: "Fresh One" });
    expect(screen.getByRole("status", { name: "Loading the track" })).toBeInTheDocument();
    expect(screen.queryByText("Staff pick")).not.toBeInTheDocument();
    answer?.();
    expect(await screen.findByRole("region", { name: "Low Tide" })).toBeInTheDocument();
    fail = false;
    await userEvent.click(within(section("Top 10 this week")).getByRole("button", { name: "Try again" }));
    expect(await within(section("Top 10 this week")).findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Low Tide" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Night Drive" })).not.toBeInTheDocument();
  });

  it("lights the record only while its own track plays (PD163)", async () => {
    topWith(FULL);
    const { store } = renderHome();
    await featured();
    const rings = () => [...screen.getAllByTestId(/^record-flare-/), screen.getByTestId("dome-flare")].map((el) => el.getAttribute("data-playing"));
    const mine = toQueueTrack({ id: "t1", title: "Night Drive", slug: "night-drive" });
    const other = toQueueTrack({ id: "t9", title: "Second Best", slug: "second-best" });
    expect(rings()).toEqual(["false", "false", "false"]);
    act(() => { store.dispatch(playRequested({ queue: [mine], index: 0 })); });
    expect(rings(), "loading").toEqual(["false", "false", "false"]);
    act(() => { store.dispatch(playbackStarted()); });
    await waitFor(() => expect(rings()).toEqual(["true", "true", "true"]));
    act(() => { store.dispatch(paused()); });
    expect(rings(), "paused").toEqual(["false", "false", "false"]);
    act(() => { store.dispatch(playRequested({ queue: [other], index: 0 })); store.dispatch(playbackStarted()); });
    expect(rings(), "another track plays").toEqual(["false", "false", "false"]);
  });

  it("offers creators a way in at the end", async () => {
    renderHome();
    await screen.findByRole("region", { name: "Night Drive" });
    const upload = within(section("Upload your music"));
    expect(upload.getByRole("link", { name: "Create a creator account" })).toHaveAttribute("href", "/creator-register");
  });
});
