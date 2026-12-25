import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { playsApi } from "@/features/plays/playsApi";
import { seoApi } from "@/features/seo/seoApi";
import { ChartPage } from "@/features/plays/components/ChartPage";
import { TrackStatsPanel } from "@/features/plays/components/TrackStatsPanel";
import { ChartsAdminPage } from "@/features/plays/components/ChartsAdminPage";

const API = "http://localhost/api/v1";
const track = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
});
const CHART = {
  chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
  computedAt: "2026-11-25T03:15:00Z", nextCursor: null,
  entries: [
    { rank: 1, previousRank: 4, track: track("t1", "Night Drive") },
    { rank: 2, previousRank: null, track: track("t2", "Glass Rain") },
    { rank: 3, previousRank: 2, track: track("t3", "Low Tide") },
  ],
};
const STATS = {
  trackId: "t1", qualifiedPlays: 1200, chartEligiblePlays: 900, filteredAsAutomated: 40, duplicates: 12, ownPlays: 3,
  belowThreshold: 7, notCountedTowardCharts: 300, whileNotVisible: 0, firstDay: "2026-11-20", lastDay: "2026-11-25",
};

let removed: string[] = [];
let added: unknown[] = [];
const server = setupServer(
  // Risk-areas P6: public pages read their head from the SEO payload; 404 here leaves the head untouched.
  http.get(`${API}/public/seo/:type/:slug`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/charts/top-100`, () => HttpResponse.json(CHART)),
  http.get(`${API}/charts/staff-picks`, () => HttpResponse.json({ ...CHART, chartType: "StaffPicks" })),
  http.get(`${API}/charts/hype`, () => HttpResponse.json({ ...CHART, chartType: "Hype", entries: [], version: null, periodStart: null, periodEnd: null })),
  http.get(`${API}/creator/tracks/t1/stats`, () => HttpResponse.json(STATS)),
  http.get(`${API}/platform/staff-picks`, () => HttpResponse.json([
    { id: "p1", sortOrder: 1, addedAt: "2026-11-25T00:00:00Z", track: track("t1", "Night Drive"), isPubliclyVisible: true },
    { id: "p2", sortOrder: 2, addedAt: "2026-11-25T00:00:00Z", track: track("t9", "Gone Track"), isPubliclyVisible: false },
  ])),
  http.post(`${API}/platform/staff-picks`, async ({ request }) => {
    added.push(await request.json());
    return HttpResponse.json({ id: "p3", sortOrder: 3, addedAt: "2026-11-25T00:00:00Z", track: track("t5", "Fresh One"), isPubliclyVisible: true }, { status: 201 });
  }),
  http.delete(`${API}/platform/staff-picks/:id`, ({ params }) => {
    removed.push(String(params.id));
    return new HttpResponse(null, { status: 204 });
  }),
  http.get(`${API}/platform/tracks/:id/play-exclusions`, () => HttpResponse.json({
    trackId: "x", qualifiedPlays: 10, chartEligiblePlays: 6, exclusions: [{ reason: "BotUserAgent", count: 4 }],
  })),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); removed = []; added = []; });
afterAll(() => server.close());

function renderAt(path: string, routePath: string, element: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [playsApi.reducerPath]: playsApi.reducer, [seoApi.reducerPath]: seoApi.reducer },
    middleware: (gd) => gd().concat(playsApi.middleware, seoApi.middleware),
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path={routePath} element={element} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("ChartPage", () => {
  it("lists the chart with movement, links and the period", async () => {
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    expect(await screen.findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    const region = screen.getByRole("region", { name: "Top 100 entries" });
    // D58: the region also holds the five-lines key (its own list), so count the chart's list.
    expect(within(within(region).getByRole("list", { name: "Top 100 entries" })).getAllByRole("listitem")).toHaveLength(3);
    expect(screen.getByText("Up from 4")).toBeInTheDocument();
    expect(screen.getByText("New")).toBeInTheDocument();
    expect(screen.getByText("Down from 2")).toBeInTheDocument();
    expect(screen.getByText(/Week of/)).toBeInTheDocument();
    // D64: the footer links to the charts too.
    expect(within(screen.getByRole("navigation", { name: "Charts" })).getByRole("link", { name: "Top 100" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByText(/neither do plays by visitors who aren't signed in/)).toBeInTheDocument();
  });

  it("renders inside the public catalog layout (UX1)", async () => {
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(document.querySelector("main#main-content")).not.toBeNull();
  });

  it("uses the shared rows: an ordered list with the column header, and skeleton rows while loading (D24)", async () => {
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    expect(screen.getByRole("status", { name: "Loading the chart" })).toBeInTheDocument();
    expect(screen.getAllByTestId("track-row-skeleton-row")).toHaveLength(10);
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("list", { name: "Top 100 entries" }).tagName).toBe("OL");
    expect(screen.getByTestId("track-list-header")).toHaveTextContent(/Genre.*Released.*Length/);
    expect(screen.getByRole("button", { name: "More actions for Night Drive" })).toBeInTheDocument();
  });

  // D69 (PP2): one box, the rank first, then the movement; the movement is under the rank below page-md, beside it from there.
  it("says the rank, then how it moved", async () => {
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    await screen.findByRole("link", { name: "Night Drive" });
    const places = screen.getAllByTestId("chart-place");
    // The number beside the arrow is hidden from screen readers, which hear "Up from 4".
    expect(places.map((p) => Array.from(p.querySelectorAll("span:not(:has(*)):not([aria-hidden])")).map((s) => s.textContent)))
      .toEqual([["1", "Up from 4"], ["2", "New"], ["3", "Down from 2"]]);
    expect(places[0]).toHaveClass("w-10", "flex-col", "page-md:flex-row");
  });

  it("shows only the rank on Staff picks", async () => {
    renderAt("/charts/staff-picks", "/charts/:type", <ChartPage />);
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.queryByTestId("chart-place")).not.toBeInTheDocument();
    expect(screen.queryByText("Up from 4")).not.toBeInTheDocument();
    const rank = within(screen.getByRole("list", { name: "Staff picks entries" })).getByText("1", { exact: true });
    expect(rank).toHaveClass("w-8");
  });

  it("says so when nothing has charted yet", async () => {
    renderAt("/charts/hype", "/charts/:type", <ChartPage />);
    expect(await screen.findByText(/No tracks have charted yet this week/)).toBeInTheDocument();
    // D58: no rows, so no key.
    expect(screen.queryByTestId("provenance-lines-key")).not.toBeInTheDocument();
  });

  // D58 (PD131, D58-C3): a chart row's text column is too narrow for the parts column (20 px at page-lg), so the chart
  // keeps genre, released and length, and every row draws its five lines under the creator line at every width.
  it("shows the key once before the chart, draws the lines under the creator, and has no Parts column", async () => {
    server.use(http.get(`${API}/charts/top-100`, () => HttpResponse.json({
      ...CHART, entries: CHART.entries.map((e, i) => ({ ...e, track: i === 0 ? { ...e.track, partOrigins: "AAAAH" } : e.track })),
    })));
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    expect(screen.getAllByTestId("track-row-skeleton-strip")[0]).not.toHaveClass("page-lg:hidden");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getAllByTestId("provenance-lines-key")).toHaveLength(1);
    const header = screen.getByTestId("track-list-header");
    expect(header).not.toHaveTextContent("Parts");
    const rows = within(screen.getByRole("list", { name: "Top 100 entries" })).getAllByRole("listitem");
    const strips = within(rows[0]).getAllByTestId("provenance-lines");
    expect(strips).toHaveLength(1);
    expect(strips[0]).not.toHaveClass("page-lg:hidden");
    expect(within(rows[1]).queryByTestId("provenance-lines")).not.toBeInTheDocument();
  });

  it("shows the chart's error state, with no key", async () => {
    server.use(http.get(`${API}/charts/top-100`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderAt("/charts/top-100", "/charts/:type", <ChartPage />);
    expect(await screen.findByText("This chart could not be loaded.")).toBeInTheDocument();
    expect(screen.queryByTestId("provenance-lines-key")).not.toBeInTheDocument();
  });
});

describe("TrackStatsPanel", () => {
  it("shows totals and the coarse categories only", async () => {
    renderAt("/x", "/x", <TrackStatsPanel trackId="t1" />);
    expect(await screen.findByText("1,200")).toBeInTheDocument();
    expect(screen.getByText("900")).toBeInTheDocument();
    expect(screen.getByText("Filtered as automated")).toBeInTheDocument();
    expect(screen.getByText(/300 of your plays came from visitors/)).toBeInTheDocument();
    expect(screen.queryByText(/BotUserAgent|Velocity/)).not.toBeInTheDocument();
  });
});

describe("ChartsAdminPage", () => {
  it("removes a staff pick only after confirmation, and marks picks that are no longer public", async () => {
    const user = userEvent.setup();
    renderAt("/platform/charts", "/platform/charts", <ChartsAdminPage />);
    expect(await screen.findByText(/not public, hidden from the chart/)).toBeInTheDocument();

    await user.click(screen.getAllByRole("button", { name: "Remove" })[0]);
    expect(await screen.findByRole("alertdialog")).toBeInTheDocument();
    expect(removed).toHaveLength(0);
    await user.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Remove" }));
    await waitFor(() => expect(removed).toEqual(["p1"]));
  });

  it("adds a staff pick from a pasted track link", async () => {
    const user = userEvent.setup();
    renderAt("/platform/charts", "/platform/charts", <ChartsAdminPage />);
    await user.type(await screen.findByLabelText(/Add a track/), "https://synthcrate.example/track/fresh-one");
    await user.click(screen.getByRole("button", { name: "Add" }));
    await waitFor(() => expect(added).toEqual([{ trackSlug: "fresh-one" }]));
    expect(await screen.findByText("Fresh One added to the staff picks.")).toBeInTheDocument();
  });

  it("inspects a track's exclusions by exact reason", async () => {
    const user = userEvent.setup();
    renderAt("/platform/charts", "/platform/charts", <ChartsAdminPage />);
    const input = await screen.findByLabelText("Track id");
    expect(screen.getByRole("button", { name: "Inspect" })).toBeDisabled();
    await user.type(input, "3f2504e0-4f89-11d3-9a0c-0305e82c3301");
    await user.click(screen.getByRole("button", { name: "Inspect" }));
    expect(await screen.findByText("BotUserAgent")).toBeInTheDocument();
  });
});
