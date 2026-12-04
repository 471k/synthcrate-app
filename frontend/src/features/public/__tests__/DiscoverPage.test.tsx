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

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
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
    // D24: the skeleton is the loading status; the result-count announcer is a second, empty status.
    expect(screen.getByRole("status", { name: "Loading tracks" })).toHaveTextContent(/loading tracks/i);
  });

  it("lists tracks with links to the track and the creator, and the placeholder lede", async () => {
    renderAt();
    expect(screen.getByRole("heading", { level: 1, name: "Discover" })).toBeInTheDocument();
    expect(screen.getByText("Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals.")).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    expect(screen.getAllByRole("link", { name: "Ana Kola" })[0]).toHaveAttribute("href", "/artist/ana");
    // D24 DP5: the generator moved behind each row's provenance icon.
    expect(screen.getByRole("button", { name: "How Night Drive was made" })).toBeInTheDocument();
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

describe("DiscoverPage (D24: wide browse listing)", () => {
  it("uses the wide layout and a table list without the old boxed border", async () => {
    const { container } = renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    expect(container.querySelector("main#main-content")?.className).toContain("max-w-6xl");
    expect(screen.getByRole("list", { name: "Tracks" }).className).not.toMatch(/\bborder\b/);
  });

  it("shows skeleton rows while the tracks load", () => {
    server.use(http.get(`${API}/tracks`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderAt();
    expect(screen.getByRole("status", { name: "Loading tracks" })).toBeInTheDocument();
    expect(screen.getAllByTestId("track-row-skeleton-row")).toHaveLength(8);
  });

  it("puts the count in the list's header row when unfiltered, hiding the line from page-lg; filtered, the line stays (D26 DP13)", async () => {
    const { container } = renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const header = screen.getByTestId("track-list-header");
    expect(within(header).getByText("45 tracks")).toBeInTheDocument();
    expect(within(header).queryByText("Title")).not.toBeInTheDocument();
    const line = screen.getAllByText("45 tracks").find((el) => !header.contains(el))?.parentElement;
    expect(line).toHaveClass("page-lg:hidden");
    expect(container.querySelector("main")).toHaveClass("pt-6");
    cleanup();

    renderAt("/discover?vocals=Instrumental");
    await screen.findByRole("link", { name: "Night Drive" });
    const filteredHeader = screen.getByTestId("track-list-header");
    expect(within(filteredHeader).getByText("Title")).toBeInTheDocument();
    expect(within(filteredHeader).queryByText(/tracks/)).not.toBeInTheDocument();
    expect(screen.getByText("45 tracks match").parentElement).not.toHaveClass("page-lg:hidden");
  });

  it("counts the tracks: n tracks, 1 track, and n tracks match when filtered", async () => {
    renderAt();
    // Unfiltered, the count is in the header row and in the line shown below page-lg (D26 DP13).
    expect(await screen.findAllByText("45 tracks")).toHaveLength(2);
    cleanup();
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([track("t1", "Night Drive")]))));
    renderAt();
    expect(await screen.findAllByText("1 track")).toHaveLength(2);
    cleanup();
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([track("t1", "Night Drive"), track("t2", "Glass Rain")], 1, 1234))));
    renderAt("/discover?vocals=Instrumental");
    expect(await screen.findByText("1,234 tracks match")).toBeInTheDocument();
  });

  it("shows one removable chip per filter; removing one updates the URL and resets the page", async () => {
    renderAt("/discover?genre=synthwave&generator=suno&vocals=Instrumental&page=2");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(await screen.findByRole("button", { name: "Remove filter Genre: Synthwave" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Remove filter Made with: Suno" })).toBeInTheDocument();
    const vocalsChip = screen.getByRole("button", { name: "Remove filter Vocals: Instrumental (no vocals)" });
    await userEvent.click(vocalsChip);
    const search = screen.getByTestId("search").textContent ?? "";
    expect(search).toContain("genre=synthwave");
    expect(search).toContain("generator=suno");
    expect(search).not.toContain("vocals=");
    expect(search).not.toContain("page=");
  });

  it("offers Clear all from two chips, which clears every filter but keeps the sort", async () => {
    renderAt("/discover?genre=synthwave&vocals=Instrumental&sort=title");
    await screen.findByRole("link", { name: "Night Drive" });
    await userEvent.click(screen.getByRole("button", { name: "Clear all" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    cleanup();
    renderAt("/discover?genre=synthwave");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.queryByRole("button", { name: "Clear all" })).not.toBeInTheDocument();
  });

  it("writes the sort to the URL, resets the page, and passes it to the API", async () => {
    renderAt("/discover?page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Sort" }));
    await user.click(await screen.findByRole("option", { name: "Title A–Z" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    await waitFor(() => expect(lastQuery).toContain("sort=title"));
    await user.click(screen.getByRole("combobox", { name: "Sort" }));
    await user.click(await screen.findByRole("option", { name: "Newest first" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("writes the page size to the URL, resets the page, and asks the API for 50", async () => {
    renderAt("/discover?page=2");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Per page" }));
    await user.click(await screen.findByRole("option", { name: "50" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?perPage=50$/);
    await waitFor(() => expect(lastQuery).toContain("pageSize=50"));
  });

  it("sets noindex for a sort or a page size, with the canonical unchanged", async () => {
    for (const query of ["sort=oldest", "perPage=50"]) {
      renderAt(`/discover?${query}&page=2`);
      await screen.findByRole("link", { name: "Night Drive" });
      expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
      expect(document.querySelector('link[rel="canonical"]')?.getAttribute("href")).toMatch(/\/discover\?page=2$/);
      cleanup();
    }
  });

  it("falls back to the defaults for an unknown sort or page size, and never sends them", async () => {
    renderAt("/discover?sort=plays&perPage=1000");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(lastQuery).not.toContain("sort=");
    expect(lastQuery).toContain("pageSize=20");
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
    expect(screen.getByRole("combobox", { name: "Sort" })).toHaveTextContent("Newest first");
  });

  it("disables a filter whose options failed to load, says so and retries; the tracks still load", async () => {
    let genreCalls = 0;
    server.use(
      http.get(`${API}/genres`, () => {
        genreCalls += 1;
        return genreCalls === 1 ? HttpResponse.json({ message: "boom" }, { status: 500 }) : HttpResponse.json({ genres: [{ id: "g1", name: "Synthwave", slug: "synthwave" }] });
      }),
      http.get(`${API}/ai-generators`, () => HttpResponse.json({ message: "boom" }, { status: 500 })),
    );
    renderAt();
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(await screen.findByText("Couldn't load genres.")).toBeInTheDocument();
    expect(screen.getByText("Couldn't load generators.")).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: "Genre" })).toBeDisabled();
    const retry = screen.getAllByRole("button", { name: "Try again" })[0];
    await userEvent.click(retry);
    await waitFor(() => expect(screen.getByRole("combobox", { name: "Genre" })).toBeEnabled());
    expect(screen.queryByText("Couldn't load genres.")).not.toBeInTheDocument();
  });

  it("describes Made with by its hint", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("combobox", { name: "Made with" })).toHaveAccessibleDescription("The AI tool the creator used.");
  });

  it("marks a set filter as active", async () => {
    renderAt("/discover?vocals=Instrumental");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("combobox", { name: "Vocals" })).toHaveAttribute("data-active", "true");
    expect(screen.getByRole("combobox", { name: "Genre" })).not.toHaveAttribute("data-active");
  });

  it("on a phone, opens the filter sheet, applies a filter and shows the count", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    await user.click(within(sheet).getByRole("combobox", { name: "Vocals" }));
    await user.click(await screen.findByRole("option", { name: "Instrumental (no vocals)" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?vocals=Instrumental");
    expect(await within(sheet).findByRole("button", { name: "Show 45 tracks" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Filters (1)", hidden: true })).toBeInTheDocument();
  });
});

describe("DiscoverPage (D37: AI involvement filter)", () => {
  it("renders AI involvement with its options and the one-line hint", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const select = screen.getByRole("combobox", { name: "AI involvement" });
    expect(select).toHaveAccessibleDescription("From the creator's declaration.");
    const user = userEvent.setup();
    await user.click(select);
    expect(await screen.findByRole("option", { name: "All" })).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Fully AI" })).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "AI-assisted" })).toBeInTheDocument();
  });

  it("writes the choice to the URL, resets the page, passes it to the API, and All clears it", async () => {
    renderAt("/discover?page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "AI involvement" }));
    await user.click(await screen.findByRole("option", { name: "Fully AI" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?classification=FullyAi$/);
    await waitFor(() => expect(lastQuery).toContain("classification=FullyAi"));
    expect(screen.getByRole("combobox", { name: "AI involvement" })).toHaveAttribute("data-active", "true");
    await user.click(screen.getByRole("combobox", { name: "AI involvement" }));
    await user.click(await screen.findByRole("option", { name: "All" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("shows a removable chip, counts toward Clear all, and sets noindex", async () => {
    renderAt("/discover?classification=AiAssisted&genre=synthwave&sort=title");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("button", { name: "Remove filter AI involvement: AI-assisted" })).toBeInTheDocument();
    expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
    await userEvent.click(screen.getByRole("button", { name: "Clear all" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    cleanup();
    renderAt("/discover?classification=AiAssisted&genre=synthwave");
    await screen.findByRole("link", { name: "Night Drive" });
    await userEvent.click(screen.getByRole("button", { name: "Remove filter AI involvement: AI-assisted" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?genre=synthwave$/);
  });

  it("falls back to no filter for an unknown value, and never sends it", async () => {
    renderAt("/discover?classification=Human");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(lastQuery).not.toContain("classification");
    expect(screen.queryByRole("button", { name: /Remove filter AI involvement/ })).not.toBeInTheDocument();
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
  });

  it("on a phone, the Filters sheet holds the select with the full hint and counts it", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    const select = within(sheet).getByRole("combobox", { name: "AI involvement" });
    expect(select).toHaveAccessibleDescription(
      "From the creator's declaration: Fully AI means the music, instruments and any vocals were generated by AI.");
    await user.click(select);
    await user.click(await screen.findByRole("option", { name: "AI-assisted" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?classification=AiAssisted");
    expect(screen.getByRole("button", { name: "Filters (1)", hidden: true })).toBeInTheDocument();
  });
});
