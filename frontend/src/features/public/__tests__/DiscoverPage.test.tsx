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
import { ROUTE_META } from "@/shared/seo/siteRoutes";

const API = "http://localhost/api/v1";
const track = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
});
const PAGE = (tracks: ReturnType<typeof track>[], page = 1, totalCount = tracks.length) => ({ tracks, page, pageSize: 20, totalCount });
/** A genre of the managed list (`GET /catalog/genres`, D50); Discover lists the ones with at least one visible track. */
const option = (id: string, name: string, visibleTrackCount: number, isActive = true) => ({
  id, name, slug: name.toLowerCase().replace(/[^a-z0-9]+/g, "-"), isActive, visibleTrackCount,
  subGenres: [{ id: `${id}-sub`, name: `Deep ${name}`, slug: `${id}-deep`, isActive: true }],
});
const GENRE_OPTIONS = { items: [option("g1", "Synthwave", 3)] };

let lastQuery = "";
const server = setupServer(
  http.get(`${API}/catalog/genres`, () => HttpResponse.json(GENRE_OPTIONS)),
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

/** The Sort control in the list's header row (PD88, PD97); jsdom applies no CSS, so the grid's copy is in the DOM too. */
const headerSort = () => within(screen.getByTestId("track-list-header")).getByRole("combobox", { name: "Sort" });
const gridSortCell = () => screen.getByTestId("discover-grid-sort-cell");
const filterGrid = () => screen.getByRole("group", { name: "Filters" });
/** D37 AI4's row of five (four filters and Sort), gone since PD97: the grid must never carry it again. */
const FIVE_IN_A_ROW = "page-lg:grid-cols-[repeat(4,minmax(0,1fr))_minmax(10rem,auto)]";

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

describe("DiscoverPage five lines (D58 PD131)", () => {
  it("loading: the skeleton reserves the strip's footprint", () => {
    server.use(http.get(`${API}/tracks`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderAt();
    expect(screen.getByRole("status", { name: "Loading tracks" })).toBeInTheDocument();
    expect(screen.getAllByTestId("track-row-skeleton-strip").length).toBeGreaterThan(0);
    expect(screen.queryByTestId("provenance-lines-key")).not.toBeInTheDocument();
  });

  it("shows the key once, before the list, and draws each row's lines; a row without partOrigins draws none", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([
      { ...track("t1", "Night Drive"), partOrigins: "AHSNH" } as ReturnType<typeof track>,
      track("t2", "Glass Rain"),
    ]))));
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const keys = screen.getAllByTestId("provenance-lines-key");
    expect(keys).toHaveLength(1);
    const list = screen.getByRole("list", { name: "Tracks" });
    expect(keys[0].compareDocumentPosition(list) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    const [withLines, without] = within(list).getAllByRole("listitem");
    expect(within(withLines).getAllByTestId("provenance-lines").length).toBeGreaterThan(0);
    expect(within(without).queryByTestId("provenance-lines")).not.toBeInTheDocument();
    expect(screen.getByTestId("track-list-header")).toHaveTextContent(/Parts.*Genre.*Released.*Length/);
  });

  it("error and empty: the existing states, no key and nothing thrown", async () => {
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderAt();
    expect(await screen.findByText("The tracks could not be loaded.")).toBeInTheDocument();
    expect(screen.queryByTestId("provenance-lines-key")).not.toBeInTheDocument();
    cleanup();
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([]))));
    renderAt();
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.queryByTestId("provenance-lines-key")).not.toBeInTheDocument();
  });
});

describe("DiscoverPage (UX4: the music browse page)", () => {
  it("shows loading first", () => {
    server.use(http.get(`${API}/tracks`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderAt();
    // D24: the skeleton is the loading status; the result-count announcer is a second, empty status.
    expect(screen.getByRole("status", { name: "Loading tracks" })).toHaveTextContent(/loading tracks/i);
  });

  it("lists tracks with links to the track and the creator, and the interim lede (PD89)", async () => {
    renderAt();
    expect(screen.getByRole("heading", { level: 1, name: "Discover" })).toBeInTheDocument();
    expect(screen.getByText("Browse every track on SynthCrate. Filter by genre, AI tool, vocals or AI use.")).toBeInTheDocument();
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

  it("writes the sort chosen in the list header to the URL, resets the page, and passes it to the API", async () => {
    renderAt("/discover?page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(headerSort());
    await user.click(await screen.findByRole("option", { name: "Title A–Z" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    await waitFor(() => expect(lastQuery).toContain("sort=title"));
    expect(headerSort()).toHaveTextContent("Title A–Z");
    await user.click(headerSort());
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
    expect(headerSort()).toHaveTextContent("Newest first");
  });

  it("disables a filter whose options failed to load, says so and retries; the tracks still load", async () => {
    let genreCalls = 0;
    server.use(
      http.get(`${API}/catalog/genres`, () => {
        genreCalls += 1;
        return genreCalls === 1 ? HttpResponse.json({ message: "boom" }, { status: 500 }) : HttpResponse.json(GENRE_OPTIONS);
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

  // D50 GS5: the options come from the managed list, and only genres that have a visible track are offered. A genre
  // that was switched off but still has tracks stays (its page stays too); sub-genres are never offered here.
  it("offers the genres that have visible tracks, inactive ones included, and no sub-genres", async () => {
    server.use(http.get(`${API}/catalog/genres`, () => HttpResponse.json({
      items: [option("g0", "Ambient", 0), option("g2", "Dubstep", 2, false), option("g3", "House", 1), option("g4", "Techno", 0)],
    })));
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    const genre = screen.getByRole("combobox", { name: "Genre" });
    await waitFor(() => expect(genre).toBeEnabled());
    await user.click(genre);
    await screen.findByRole("option", { name: "House" });
    expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual(["All", "Dubstep", "House"]);
    await user.click(screen.getByRole("option", { name: "House" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?genre=house");
    expect(lastQuery).toContain("genre=house");
    expect(await screen.findByRole("button", { name: "Remove filter Genre: House" })).toBeInTheDocument();
  });

  it("shows an empty Genre filter, still usable, while no genre has a visible track", async () => {
    server.use(http.get(`${API}/catalog/genres`, () => HttpResponse.json({ items: [option("g0", "Ambient", 0)] })));
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    const genre = screen.getByRole("combobox", { name: "Genre" });
    await waitFor(() => expect(genre).toBeEnabled());
    await user.click(genre);
    await screen.findByRole("option", { name: "All" });
    expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual(["All"]);
  });

  it("describes Made with by its hint", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("combobox", { name: "Made with" })).toHaveAccessibleDescription("The AI tool the creator used.");
  });

  // D62: two of the five filters have a hint, which made the row ragged. In the row it is for screen readers only.
  it("shows a hint in the Filters sheet and keeps it for screen readers in the filter row", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const row = screen.getByRole("group", { name: "Filters" });
    expect(within(row).getByText("The AI tool the creator used.")).toHaveClass("sr-only");
    expect(within(row).getByText("From the creator's declaration.")).toHaveClass("sr-only");
    await userEvent.click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    expect(within(sheet).getByText("The AI tool the creator used.")).not.toHaveClass("sr-only");
    expect(within(sheet).getByText(/^From the creator's declaration: Fully AI means/)).not.toHaveClass("sr-only");
  });

  it("marks a set filter as active", async () => {
    renderAt("/discover?vocals=Instrumental");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("combobox", { name: "Vocals" })).toHaveAttribute("data-active", "true");
    expect(screen.getByRole("combobox", { name: "Genre" })).not.toHaveAttribute("data-active");
  });

  // D54 (PD122): in the grid the facet's name sits inside the trigger; the real label still names the control.
  it("names each grid filter inside its trigger, with no visible label row, and keeps the accessible names", async () => {
    renderAt("/discover?vocals=Instrumental");
    await screen.findByRole("link", { name: "Night Drive" });
    for (const [name, value] of [["Genre", "All"], ["Made with", "All"], ["Vocals", "Instrumental (no vocals)"], ["AI use", "All"], ["Released", "Any time"]]) {
      const trigger = within(filterGrid()).getByRole("combobox", { name });
      const prefix = within(trigger).getByText(name);
      expect(prefix, name).toHaveAttribute("aria-hidden", "true");
      expect(prefix, name).toHaveClass("shrink-0", "text-muted-foreground");
      await waitFor(() => expect(trigger, name).toHaveTextContent(`${name}${value}`));
      expect(filterGrid().querySelector(`label[for="${trigger.id}"]`), name).toHaveClass("sr-only");
      expect(trigger, name).toHaveClass("min-h-11");
    }
    const active = within(filterGrid()).getByRole("combobox", { name: "Vocals" });
    expect(active).toHaveAttribute("data-active", "true");
    expect(active).toHaveClass("border-primary", "font-medium");
    expect(active).not.toHaveClass("font-normal");
    // The boundary token stays: no lighter border on a filter that isn't set.
    expect(within(filterGrid()).getByRole("combobox", { name: "Genre" })).toHaveClass("border-input", "font-normal");
    // Sort is not a filter: it keeps its visible label (PD97).
    expect(within(gridSortCell()).getByText("Sort", { selector: "label" })).not.toHaveClass("sr-only");
  });

  it("keeps the visible labels above the filters in the phone sheet", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    await userEvent.setup().click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    for (const name of ["Genre", "Made with", "Vocals", "AI use", "Released"]) {
      const trigger = within(sheet).getByRole("combobox", { name });
      expect(sheet.querySelector(`label[for="${trigger.id}"]`), name).not.toHaveClass("sr-only");
      expect(within(trigger).queryByText(name), name).not.toBeInTheDocument();
    }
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

describe("DiscoverPage (D48 and D49: Sort in the list header, PD88, DA3 and PD97)", () => {
  it("unfiltered with tracks, puts Sort in the header row after the count, and hides the grid's copy from page-lg", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const header = screen.getByTestId("track-list-header");
    const sort = headerSort();
    expect(sort).toHaveAttribute("id", "discover-sort");
    expect(sort).toHaveClass("min-h-11");
    // A visible label before the trigger, and the count before both, in one first cell.
    const label = within(header).getByText("Sort", { selector: "label" });
    expect(label).toHaveAttribute("for", "discover-sort");
    const cell = within(header).getByText("45 tracks").parentElement;
    expect(cell).toHaveClass("flex", "items-center", "justify-between");
    expect(cell).toContainElement(sort);
    expect(within(header).getByText("45 tracks").compareDocumentPosition(sort) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    // The filter grid is five columns from page-lg (D53 added Released) and its own Sort gives way there (visibility class last).
    expect(filterGrid()).toHaveClass("page-md:grid-cols-3", "page-lg:grid-cols-5");
    expect(filterGrid()).not.toHaveClass(FIVE_IN_A_ROW);
    expect(gridSortCell().className).toMatch(/page-lg:hidden$/);
    expect(within(gridSortCell()).getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-grid-sort");
    expect(within(filterGrid()).getAllByRole("combobox").map((c) => c.id)).toEqual(
      ["discover-genre", "discover-generator", "discover-vocals", "discover-classification", "discover-released", "discover-grid-sort"]);
  });

  // PD97 (D49): Sort no longer moves when a filter is set. DB1: the filtered header says "Title", then Sort.
  it("with a filter set, keeps Sort in the header row beside Title, and the grid stays five columns", async () => {
    renderAt("/discover?vocals=Instrumental&sort=oldest&page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const header = screen.getByTestId("track-list-header");
    const title = within(header).getByText("Title");
    expect(title).toHaveAttribute("aria-hidden", "true");
    const sort = headerSort();
    expect(sort).toHaveAttribute("id", "discover-sort");
    expect(sort).toHaveClass("min-h-11");
    expect(sort).toHaveTextContent("Oldest first");
    // One first cell: the column's label, then Sort right-aligned; the count stays on the line with the chips.
    expect(title.parentElement).toHaveClass("flex", "items-center", "justify-between");
    expect(title.parentElement).toContainElement(sort);
    expect(title.compareDocumentPosition(sort) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(within(header).queryByText(/tracks/)).not.toBeInTheDocument();
    expect(screen.getByText("45 tracks match").parentElement).not.toHaveClass("page-lg:hidden");
    expect(filterGrid()).toHaveClass("page-md:grid-cols-3", "page-lg:grid-cols-5");
    expect(filterGrid()).not.toHaveClass(FIVE_IN_A_ROW);
    expect(gridSortCell().className).toMatch(/page-lg:hidden$/);
    // Changing it there keeps the filter, updates ?sort= and resets the page.
    const user = userEvent.setup();
    await user.click(sort);
    await user.click(await screen.findByRole("option", { name: "Title A–Z" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?vocals=Instrumental&sort=title$/);
    await waitFor(() => expect(lastQuery).toContain("sort=title"));
    expect(headerSort()).toHaveTextContent("Title A–Z");
  });

  // DB2 (D49): with no tracks there is nothing to sort, so from page-lg there is no Sort control at all; the grid's
  // copy stays in the DOM for page-md to page-lg, hidden from page-lg.
  it("has no header Sort when the list has no tracks: empty, filtered and empty, and an error", async () => {
    const noHeaderSort = () => {
      expect(screen.queryByTestId("track-list-header")).not.toBeInTheDocument();
      expect(document.getElementById("discover-sort")).toBeNull();
      expect(filterGrid()).toHaveClass("page-lg:grid-cols-5");
      expect(filterGrid()).not.toHaveClass(FIVE_IN_A_ROW);
      expect(gridSortCell().className).toMatch(/page-lg:hidden$/);
      expect(screen.getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-grid-sort");
    };
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json(PAGE([]))));
    renderAt();
    await screen.findByText("No tracks yet");
    noHeaderSort();
    cleanup();
    renderAt("/discover?genre=synthwave");
    await screen.findByText("No tracks match these filters");
    noHeaderSort();
    cleanup();
    server.use(http.get(`${API}/tracks`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderAt();
    await screen.findByText("The tracks could not be loaded.");
    noHeaderSort();
  });

  // D48-C1, extended by DB2 to filtered loads: the filter row has its final shape from the first frame.
  it("lays the grid out as five columns while a list first loads, filtered or not", () => {
    server.use(http.get(`${API}/tracks`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    for (const path of ["/discover", "/discover?genre=synthwave"]) {
      renderAt(path);
      expect(filterGrid(), path).toHaveClass("page-lg:grid-cols-5");
      expect(filterGrid(), path).not.toHaveClass(FIVE_IN_A_ROW);
      expect(gridSortCell(), path).toHaveClass("page-lg:hidden");
      cleanup();
    }
  });

  it("gives each Sort control its own id, one of each, the Filters sheet's included", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    expect(within(sheet).getAllByRole("combobox").map((c) => c.id)).toEqual(
      ["discover-sheet-genre", "discover-sheet-generator", "discover-sheet-vocals", "discover-sheet-classification", "discover-sheet-released", "discover-sheet-sort"]);
    for (const id of ["discover-sort", "discover-grid-sort", "discover-sheet-sort"]) {
      expect(document.querySelectorAll(`[id="${id}"]`), id).toHaveLength(1);
      expect(document.querySelectorAll(`label[for="${id}"]`), `label for ${id}`).toHaveLength(1);
    }
    await user.click(within(sheet).getByRole("combobox", { name: "Sort" }));
    await user.click(await screen.findByRole("option", { name: "Oldest first" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?sort=oldest");
  });

  it("keeps the three Sort ids unique with a filter set (PD97)", async () => {
    renderAt("/discover?vocals=Instrumental");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Filters (1)" }));
    await screen.findByRole("dialog", { name: "Filter tracks" });
    for (const id of ["discover-sort", "discover-grid-sort", "discover-sheet-sort"]) {
      expect(document.querySelectorAll(`[id="${id}"]`), id).toHaveLength(1);
      expect(document.querySelectorAll(`label[for="${id}"]`), `label for ${id}`).toHaveLength(1);
    }
  });

  it("uses the interim description for the page's meta tags (PD89)", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const text = "Browse every track on SynthCrate. Filter by genre, AI tool, vocals or AI use.";
    expect(ROUTE_META["/discover"].description).toBe(text);
    expect(document.querySelector('meta[name="description"]')?.getAttribute("content")).toBe(text);
  });
});

describe("DiscoverPage (D37: the AI use filter; renamed from AI label by PD91)", () => {
  it("renders AI use with its options and the one-line hint", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const select = screen.getByRole("combobox", { name: "AI use" });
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
    await user.click(screen.getByRole("combobox", { name: "AI use" }));
    await user.click(await screen.findByRole("option", { name: "Fully AI" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?classification=FullyAi$/);
    await waitFor(() => expect(lastQuery).toContain("classification=FullyAi"));
    expect(screen.getByRole("combobox", { name: "AI use" })).toHaveAttribute("data-active", "true");
    await user.click(screen.getByRole("combobox", { name: "AI use" }));
    await user.click(await screen.findByRole("option", { name: "All" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("shows a removable chip, counts toward Clear all, and sets noindex", async () => {
    renderAt("/discover?classification=AiAssisted&genre=synthwave&sort=title");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("button", { name: "Remove filter AI use: AI-assisted" })).toBeInTheDocument();
    expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
    await userEvent.click(screen.getByRole("button", { name: "Clear all" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    cleanup();
    renderAt("/discover?classification=AiAssisted&genre=synthwave");
    await screen.findByRole("link", { name: "Night Drive" });
    await userEvent.click(screen.getByRole("button", { name: "Remove filter AI use: AI-assisted" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?genre=synthwave$/);
  });

  it("falls back to no filter for an unknown value, and never sends it", async () => {
    renderAt("/discover?classification=Human");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(lastQuery).not.toContain("classification");
    expect(screen.queryByRole("button", { name: /Remove filter AI use/ })).not.toBeInTheDocument();
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
  });

  it("on a phone, the Filters sheet holds the select with the full hint and counts it", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Filters" }));
    const sheet = await screen.findByRole("dialog", { name: "Filter tracks" });
    const select = within(sheet).getByRole("combobox", { name: "AI use" });
    expect(select).toHaveAccessibleDescription(
      "From the creator's declaration: Fully AI means the music, instruments and any vocals were generated by AI.");
    await user.click(select);
    await user.click(await screen.findByRole("option", { name: "AI-assisted" }));
    expect(screen.getByTestId("search")).toHaveTextContent("?classification=AiAssisted");
    expect(screen.getByRole("button", { name: "Filters (1)", hidden: true })).toBeInTheDocument();
  });
});

describe("DiscoverPage (D53, L5: the Released filter)", () => {
  it("offers Any time and the three windows", async () => {
    renderAt();
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Released" }));
    expect((await screen.findAllByRole("option")).map((o) => o.textContent)).toEqual(["Any time", "Past week", "Past month", "Past year"]);
  });

  it("writes the window to the URL, resets the page, passes it to the API, and Any time clears it", async () => {
    renderAt("/discover?page=3");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Released" }));
    await user.click(await screen.findByRole("option", { name: "Past week" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?released=7d$/);
    await waitFor(() => expect(lastQuery).toContain("released=7d"));
    expect(screen.getByRole("combobox", { name: "Released" })).toHaveAttribute("data-active", "true");
    await user.click(screen.getByRole("combobox", { name: "Released" }));
    await user.click(await screen.findByRole("option", { name: "Any time" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("shows a removable chip, counts toward Clear all, and sets noindex", async () => {
    renderAt("/discover?released=365d&genre=synthwave&sort=title");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(screen.getByRole("button", { name: "Remove filter Released: Past year" })).toBeInTheDocument();
    expect(document.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("noindex,follow");
    await userEvent.click(screen.getByRole("button", { name: "Clear all" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^\?sort=title$/);
    cleanup();
    renderAt("/discover?released=30d");
    await screen.findByRole("link", { name: "Night Drive" });
    await userEvent.click(screen.getByRole("button", { name: "Remove filter Released: Past month" }));
    expect(screen.getByTestId("search")).toHaveTextContent(/^$/);
  });

  it("ignores a window it doesn't know, sending nothing to the API", async () => {
    renderAt("/discover?released=2d");
    await screen.findByRole("link", { name: "Night Drive" });
    expect(lastQuery).not.toContain("released");
    expect(screen.queryByRole("button", { name: /Remove filter Released/ })).not.toBeInTheDocument();
  });
});
