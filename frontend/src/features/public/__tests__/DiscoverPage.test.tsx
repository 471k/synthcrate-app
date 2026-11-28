import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Routes, Route, useLocation } from "react-router-dom";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { DiscoverPage } from "@/features/public/components/DiscoverPage";

const API = "http://localhost/api/v1";
const track = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
});
const PAGE = (tracks: ReturnType<typeof track>[], page = 1, totalCount = tracks.length) => ({ tracks, page, pageSize: 20, totalCount });

let lastQuery = "";
const server = setupServer(
  http.get(`${API}/genres`, () => HttpResponse.json({ genres: [{ id: "g1", name: "Synthwave", slug: "synthwave" }] })),
  http.get(`${API}/ai-generators`, () => HttpResponse.json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])),
  http.get(`${API}/tracks`, ({ request }) => {
    lastQuery = new URL(request.url).search;
    return HttpResponse.json(PAGE([track("t1", "Night Drive"), track("t2", "Glass Rain")], 1, 45));
  }),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); lastQuery = ""; });
afterAll(() => server.close());

function LocationProbe() {
  const { search } = useLocation();
  return <div data-testid="search">{search}</div>;
}

function renderAt(path = "/discover") {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path="/discover" element={<><DiscoverPage /><LocationProbe /></>} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("DiscoverPage (UX4: the music browse page)", () => {
  it("shows loading first", () => {
    server.use(http.get(`${API}/tracks`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderAt();
    expect(screen.getByRole("status")).toHaveTextContent(/loading tracks/i);
  });

  it("lists tracks with links to the track and the creator, and the placeholder lede", async () => {
    renderAt();
    expect(screen.getByRole("heading", { level: 1, name: "Discover" })).toBeInTheDocument();
    expect(screen.getByText("Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals.")).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    expect(screen.getAllByRole("link", { name: "Ana Kola" })[0]).toHaveAttribute("href", "/artist/ana");
    expect(screen.getAllByText(/Made with Suno/)[0]).toBeInTheDocument();
    expect(lastQuery).toContain("pageSize=20");
  });

  it("shows an error with Try again", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderAt();
    expect(await screen.findByText("The tracks could not be loaded.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Try again" })).toBeInTheDocument();
  });

  it("shows the empty catalog state", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([]))));
    renderAt();
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.getByText("New tracks appear here as creators publish them.")).toBeInTheDocument();
  });

  it("shows the empty filter result with Clear filters, which clears the URL", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([]))));
    renderAt("/discover?vocals=HumanVocals");
    expect(await screen.findByText("No tracks match these filters")).toBeInTheDocument();
    const clear = screen.getAllByRole("button", { name: "Clear filters" });
    await userEvent.click(clear[clear.length - 1]);
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("says a filter doesn't exist when the API answers 404 for an unknown slug", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })));
    renderAt("/discover?genre=nope");
    expect(await screen.findByText("That filter doesn't exist")).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Clear filters" }).length).toBeGreaterThan(0);
  });

  it("passes the URL filters to the API", async () => {
    renderAt("/discover?genre=synthwave&generator=suno&vocals=Instrumental&page=2");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(lastQuery).toContain("genre=synthwave");
    expect(lastQuery).toContain("generator=suno");
    expect(lastQuery).toContain("vocals=Instrumental");
    expect(lastQuery).toContain("page=2");
  });

  it("writes a chosen filter to the URL and resets the page", async () => {
    renderAt("/discover?page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Vocals" }));
    await user.click(await screen.findByRole("option", { name: "Instrumental (no vocals)" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?vocals=Instrumental");
    expect(screen.getByTestId("search").textContent).not.toContain("page=");
  });

  it("renders numbered pagination links that carry the filters, with aria-current on the current page", async () => {
    renderAt("/discover?genre=synthwave&page=2");
    await screen.findByRole("link", { name: "Night Drive" });
    const nav = screen.getByRole("navigation", { name: "Pagination" });
    expect(within(nav).getByRole("link", { name: "Page 2" })).toHaveAttribute("aria-current", "page");
    expect(within(nav).getByRole("link", { name: "Page 3" })).toHaveAttribute("href", "/discover?genre=synthwave&page=3");
    expect(within(nav).getByRole("link", { name: "Page 1" })).toHaveAttribute("href", "/discover?genre=synthwave");
    expect(within(nav).getByRole("link", { name: "Previous" })).toBeInTheDocument();
    expect(within(nav).getByRole("link", { name: "Last" })).toHaveAttribute("href", "/discover?genre=synthwave&page=3");
  });

  it("sets noindex on filtered views and a self-canonical on unfiltered pages", async () => {
    renderAt("/discover?page=2");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(document.querySelector('link[rel="canonical"]')?.getAttribute("href")).toMatch(/\/discover\?page=2$/);
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
    cleanup();
    renderAt("/discover?genre=synthwave");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
  });

  it("has no tattoo, portfolio, studio or review copy, and renders inside the public catalog layout", async () => {
    const { container } = renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    expect(container.textContent ?? "").not.toMatch(/tattoo|portfolio|studio|review/i);
    expect(container.querySelector("main#main-content")).not.toBeNull();
    expect(screen.getByRole("banner", { name: "Site header" })).toBeInTheDocument();
  });
});
