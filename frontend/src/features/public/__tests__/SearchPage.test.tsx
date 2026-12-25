import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Routes, Route, useLocation } from "react-router-dom";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { SearchPage } from "@/features/public/components/SearchPage";

const API = "http://localhost/api/v1";
const track = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
  coverUrl: null, durationMs: 200000, publishedAt: "2026-12-01T00:00:00Z", genreName: null, genreSlug: null, vocalsMode: null,
});
const group = <T,>(items: T[], count = items.length, countCapped = false, hasMore = false) => ({ items, count, countCapped, hasMore });
const RELEASE = { id: "r1", title: "Nebula Sessions", slug: "nebula-sessions", creatorName: "Ana Kola", creatorSlug: "ana", coverUrl: null, publishedAt: null };
const CREATOR = { id: "c1", name: "Nebula Kid", slug: "nebula-kid", imageUrl: null };
const ALL = {
  type: "all", page: 1,
  tracks: group([track("t1", "Nebula Drive"), track("t2", "Nebula Rain")], 50, true, true),
  releases: group([RELEASE]),
  creators: group([CREATOR]),
};

let lastQuery = "";
let requests = 0;
const server = setupServer(
  http.get(`${API}/search`, ({ request }) => {
    requests++;
    lastQuery = new URL(request.url).search;
    const type = new URL(request.url).searchParams.get("type");
    if (type === "tracks") {
      return HttpResponse.json({ type: "tracks", page: Number(new URL(request.url).searchParams.get("page") ?? "1"),
        tracks: group([track("t1", "Nebula Drive")], 50, true, true), releases: null, creators: null });
    }
    return HttpResponse.json(ALL);
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); lastQuery = ""; requests = 0; });
afterAll(() => server.close());

function LocationProbe() {
  const { pathname, search } = useLocation();
  return <div data-testid="location">{pathname + search}</div>;
}

function renderAt(path: string) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path="/search" element={<><SearchPage /><LocationProbe /></>} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

const main = () => screen.getByRole("main");

describe("SearchPage (D53, PD85)", () => {
  it("asks for at least two characters and sends nothing without them", async () => {
    renderAt("/search?q=n");
    expect(await screen.findByText("Search the catalog")).toBeInTheDocument();
    expect(within(main()).getByRole("button", { name: "Search" })).toBeDisabled();
    expect(screen.queryByRole("navigation", { name: "Result types" })).not.toBeInTheDocument();
    expect(requests).toBe(0);
    // Empty, the box has the focus (DS8).
    expect(within(main()).getByRole("searchbox")).toHaveFocus();
  });

  it("is noindex,follow and canonical to /search", () => {
    renderAt("/search?q=nebula");
    expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
    expect(document.querySelector('link[rel="canonical"]')?.getAttribute("href")).toMatch(/\/search$/);
  });

  it("lists tracks as a table on All too, and draws release covers square (D69, PP3)", async () => {
    renderAt("/search?q=nebula");
    expect(await screen.findByRole("link", { name: "Nebula Drive" })).toBeInTheDocument();
    expect(screen.getByTestId("track-list-header")).toHaveTextContent(/Genre.*Released.*Length/);
    const cover = screen.getByRole("link", { name: "Nebula Sessions" }).firstElementChild;
    expect(cover).toHaveClass("aspect-square", "w-full", "max-w-none");
    expect(cover).not.toHaveClass("h-24");
  });

  it("shows All as three groups with their counts, 50+ when capped, and See all links", async () => {
    renderAt("/search?q=nebula");
    expect(await screen.findByRole("link", { name: "Nebula Drive" })).toBeInTheDocument();
    expect(lastQuery).toBe("?q=nebula");
    expect(screen.getByRole("heading", { name: "Tracks 50+ tracks" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Releases 1 release" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Creators 1 creator" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "View all tracks for nebula" })).toHaveAttribute("href", "/search?q=nebula&type=tracks");
    expect(screen.queryByRole("link", { name: "View all releases for nebula" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Nebula Sessions" })).toHaveAttribute("href", "/release/nebula-sessions");
    expect(screen.getByRole("link", { name: "Nebula Kid" })).toHaveAttribute("href", "/artist/nebula-kid");
    const tabs = screen.getByRole("navigation", { name: "Result types" });
    expect(within(tabs).getAllByRole("link").map((l) => l.textContent)).toEqual(["All", "Tracks", "Releases", "Creators"]);
    expect(within(tabs).getByRole("link", { name: "All" })).toHaveAttribute("aria-current", "page");
    for (const tab of within(tabs).getAllByRole("link")) expect(tab).toHaveClass("min-h-11");
  });

  it("pages one type by 20 with Next and Previous, the page in the URL", async () => {
    renderAt("/search?q=nebula&type=tracks&page=2");
    expect(await screen.findByRole("link", { name: "Nebula Drive" })).toBeInTheDocument();
    expect(lastQuery).toBe("?q=nebula&type=tracks&page=2");
    expect(screen.getByRole("link", { name: "Tracks" })).toHaveAttribute("aria-current", "page");
    const pager = screen.getByRole("navigation", { name: "Pagination" });
    expect(within(pager).getByRole("link", { name: "Previous" })).toHaveAttribute("href", "/search?q=nebula&type=tracks");
    expect(within(pager).getByRole("link", { name: "Next" })).toHaveAttribute("href", "/search?q=nebula&type=tracks&page=3");
    expect(within(pager).getByText("Page 2")).toBeInTheDocument();
  });

  it("offers no Next on page ten, the last page", async () => {
    renderAt("/search?q=nebula&type=tracks&page=10");
    await screen.findByRole("link", { name: "Nebula Drive" });
    expect(within(screen.getByRole("navigation", { name: "Pagination" })).queryByRole("link", { name: "Next" })).not.toBeInTheDocument();
  });

  it("says when nothing matches and offers Discover", async () => {
    server.use(http.get(`${API}/search`, () => HttpResponse.json({
      type: "all", page: 1, tracks: group([]), releases: group([]), creators: group([]),
    })));
    renderAt("/search?q=zzzz");
    expect(await screen.findByText("No results for “zzzz”")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Go to Discover" })).toHaveAttribute("href", "/discover");
  });

  it("shows loading, then an error with Try again that asks again", async () => {
    server.use(http.get(`${API}/search`, async () => { await delay(50); return HttpResponse.json({ message: "boom" }, { status: 500 }); }));
    renderAt("/search?q=nebula");
    expect(await screen.findByText("The search could not be completed.")).toBeInTheDocument();
    server.resetHandlers();
    await userEvent.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByRole("link", { name: "Nebula Drive" })).toBeInTheDocument();
  });

  it("searches again from its own box, keeping the type, and the box follows the URL", async () => {
    renderAt("/search?q=nebula&type=tracks");
    await screen.findByRole("link", { name: "Nebula Drive" });
    const box = within(main()).getByRole("searchbox", { name: "Search tracks, releases and creators" });
    expect(box).toHaveValue("nebula");
    const user = userEvent.setup();
    await user.clear(box);
    await user.type(box, " drive {Enter}");
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/search\?q=drive&type=tracks$/);
    await waitFor(() => expect(lastQuery).toBe("?q=drive&type=tracks"));
  });
});
