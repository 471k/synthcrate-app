import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { seoApi, type SeoPayload } from "@/features/seo/seoApi";
import { PublicReleasePage, GenrePage } from "@/features/tracks/components/PublicCatalogPages";

const API = "http://localhost/api/v1";
const PAYLOAD: SeoPayload = {
  title: "Night Drive EP by Ana Kola | SynthCrate",
  description: "Night Drive EP, a release by Ana Kola on SynthCrate: 2 tracks.",
  canonical: "https://synthcrate.test/release/night-drive-ep",
  robots: "index,follow",
  og: { type: "music.album", title: "Night Drive EP by Ana Kola | SynthCrate", description: "Night Drive EP, a release by Ana Kola on SynthCrate: 2 tracks.",
    url: "https://synthcrate.test/release/night-drive-ep", image: "https://synthcrate.test/og-image.png", audio: null },
  jsonLd: "{\"@context\":\"https://schema.org\",\"@graph\":[{\"@type\":\"MusicAlbum\",\"name\":\"Night Drive EP\"}]}",
  heading: "Night Drive EP",
  links: [],
};
const RELEASE = {
  id: "r1", title: "Night Drive EP", slug: "night-drive-ep", creatorName: "Ana Kola", creatorSlug: "ana", publishedAt: "2026-11-27T00:00:00Z",
  tracks: [
    { id: "t1", title: "Night Drive", slug: "night-drive", durationMs: 185000, generatorName: "Suno", aiClassification: "FullyAi" },
    { id: "t2", title: "Low Tide", slug: "low-tide", durationMs: null, generatorName: null, aiClassification: null },
    { id: "t3", title: "Paper Boats", slug: "paper-boats", durationMs: 201000, generatorName: "Udio", aiClassification: "AiAssisted" },
  ],
};

const server = setupServer(
  http.get(`${API}/public/seo/release/night-drive-ep`, () => HttpResponse.json(PAYLOAD)),
  http.get(`${API}/public/seo/:type/:slug`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/releases/night-drive-ep`, () => HttpResponse.json(RELEASE)),
  http.get(`${API}/releases/empty`, () => HttpResponse.json({ ...RELEASE, slug: "empty", tracks: [] })),
  http.get(`${API}/releases/removed`, () => HttpResponse.json({ message: "This content was removed." }, { status: 410 })),
  http.get(`${API}/genres/synthwave`, () => HttpResponse.json({ id: "g1", name: "Synthwave", slug: "synthwave", tracks: [] })),
  http.get(`${API}/genres/nope`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

function renderAt(path: string, routePath: string, element: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer, [seoApi.reducerPath]: seoApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware, seoApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path={routePath} element={element} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("SeoHead", () => {
  it("sets the head from the payload, exactly as the crawler shell does, and removes it on leave", async () => {
    const view = renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    await waitFor(() => expect(document.title).toBe(PAYLOAD.title));
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute("href")).toBe(PAYLOAD.canonical);
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute("content")).toBe("index,follow");
    expect(document.head.querySelector('meta[property="og:type"]')?.getAttribute("content")).toBe("music.album");
    expect(document.head.querySelector('meta[property="og:audio"]')).toBeNull();
    expect(document.head.querySelector('script[type="application/ld+json"]')?.textContent).toBe(PAYLOAD.jsonLd);

    view.unmount();
    expect(document.head.querySelector("[data-seo-head]")).toBeNull();
  });
});

describe("PublicReleasePage", () => {
  it("lists the release's public tracks", async () => {
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive EP" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    expect(screen.getByRole("button", { name: "How Night Drive was made" })).toBeInTheDocument();
    expect(screen.getByText("3:05")).toBeInTheDocument();
  });

  // PD100 (D49): the release payload carries each track's classification, so the shared row shows its tag here too.
  it("shows the row tag for a classified track and none for a track without a label", async () => {
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    await screen.findByRole("heading", { level: 1, name: "Night Drive EP" });
    const row = (title: string) => screen.getByRole("link", { name: title }).closest("li")!;
    expect(within(row("Night Drive")).getByTestId("row-ai-tag")).toHaveTextContent("Fully AI");
    expect(within(row("Paper Boats")).getByTestId("row-ai-tag")).toHaveTextContent("AI-assisted");
    expect(within(row("Low Tide")).queryByTestId("row-ai-tag")).not.toBeInTheDocument();
    // The tag is not part of the row link's name, and the order of the release's tracks is unchanged.
    expect(within(screen.getByRole("list", { name: "Tracks" })).getAllByRole("link").map((l) => l.textContent))
      .toEqual(["Night Drive", "Low Tide", "Paper Boats"]);
  });

  it("shows the empty state when no track is public", async () => {
    renderAt("/release/empty", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByText("No tracks available")).toBeInTheDocument();
  });

  it("says removed for a taken-down release (410)", async () => {
    renderAt("/release/removed", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByRole("heading", { name: "This release was removed" })).toBeInTheDocument();
  });

  it("renders inside the public catalog layout (UX1; palette from the app scope, UX7)", async () => {
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive EP" })).toBeInTheDocument();
    // UX7: the palette comes from AppThemeScope in main.tsx; the layout itself sets no data-theme.
    expect(document.querySelectorAll("[data-theme]")).toHaveLength(0);
    expect(document.querySelector("main#main-content")).not.toBeNull();
  });

  it("shows loading first", () => {
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    expect(screen.getByRole("status")).toHaveTextContent(/loading the release/i);
  });
});

describe("GenrePage", () => {
  it("shows the empty state and the genre chart link", async () => {
    renderAt("/genre/synthwave", "/genre/:slug", <GenrePage />);
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /synthwave top 100/i })).toHaveAttribute("href", "/charts/genre-top-100?genre=synthwave");
  });

  it("renders inside the public catalog layout (UX1; palette from the app scope, UX7)", async () => {
    renderAt("/genre/synthwave", "/genre/:slug", <GenrePage />);
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    // UX7: the palette comes from AppThemeScope in main.tsx; the layout itself sets no data-theme.
    expect(document.querySelectorAll("[data-theme]")).toHaveLength(0);
    expect(document.querySelector("main#main-content")).not.toBeNull();
  });

  it("lists the genre's tracks in shared rows without a genre column (D24)", async () => {
    server.use(http.get(`${API}/genres/synthwave`, () => HttpResponse.json({
      id: "g1", name: "Synthwave", slug: "synthwave",
      tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
        coverUrl: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Synthwave", genreSlug: "synthwave", vocalsMode: null }],
    })));
    renderAt("/genre/synthwave", "/genre/:slug", <GenrePage />);
    expect(await screen.findByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/night-drive");
    expect(screen.getByTestId("track-list-header")).not.toHaveTextContent("Genre");
    expect(screen.getByTestId("track-list-header")).toHaveTextContent("Released");
    expect(screen.queryByText("Genre:")).not.toBeInTheDocument();
    expect(screen.getByText("3:05")).toBeInTheDocument();
  });

  it("says not found for an unknown genre", async () => {
    renderAt("/genre/nope", "/genre/:slug", <GenrePage />);
    expect(await screen.findByRole("heading", { name: "Genre not found" })).toBeInTheDocument();
  });
});

// D50 GS5: a genre page narrows its list to one sub-genre with `?sub=<slug>`. The select offers the sub-genres that
// have visible tracks; a narrowed view is noindex,follow, like Discover's filtered views.
describe("GenrePage: the Sub-genre filter", () => {
  const row = (id: string, title: string) => ({ id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana",
    generatorName: "Suno", coverUrl: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z", genreName: "House", genreSlug: "house", vocalsMode: null });
  const SUBS = [
    { name: "Acid House", slug: "house-acid-house", visibleTrackCount: 0 },
    { name: "Deep House", slug: "house-deep-house", visibleTrackCount: 1 },
    { name: "Tech House", slug: "house-tech-house", visibleTrackCount: 2 },
  ];
  const HOUSE = { id: "g-house", name: "House", slug: "house", subGenres: SUBS };
  const HOUSE_SEO: SeoPayload = { ...PAYLOAD, title: "House | SynthCrate", canonical: "https://synthcrate.test/genre/house", heading: "House" };
  let subs: (string | null)[] = [];

  function houseHandlers(subGenres = SUBS) {
    subs = [];
    server.use(
      http.get(`${API}/public/seo/genre/house`, () => HttpResponse.json(HOUSE_SEO)),
      http.get(`${API}/genres/house`, ({ request }) => {
        const sub = new URL(request.url).searchParams.get("sub");
        subs.push(sub);
        if (sub === "techno-raw") return HttpResponse.json({ message: "That sub-genre isn't part of this genre." }, { status: 422 });
        const tracks = sub === "house-deep-house" ? [row("t2", "Glass Rain")]
          : sub === "house-acid-house" ? []
          : [row("t1", "Night Drive"), row("t2", "Glass Rain"), row("t3", "Paper Boats")];
        return HttpResponse.json({ ...HOUSE, subGenres, tracks });
      }),
    );
  }

  function Probe() {
    const { search } = useLocation();
    return <div data-testid="search">{search}</div>;
  }
  const renderGenre = (path: string) => renderAt(path, "/genre/:slug", <><GenrePage /><Probe /></>);
  const robots = () => document.head.querySelector('meta[name="robots"]')?.getAttribute("content");

  it("offers All and the sub-genres that have visible tracks, and shows the whole genre at first", async () => {
    houseHandlers();
    renderGenre("/genre/house");
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    const select = screen.getByRole("combobox", { name: "Sub-genre" });
    expect(select).toHaveTextContent("All");
    expect(select).not.toHaveAttribute("data-active");
    expect(select.className).toContain("min-h-11");
    expect(screen.getByRole("list", { name: "Latest House tracks" })).toBeInTheDocument();
    // The open list hides the rest of the page from assistive technology, so the options are read last.
    await userEvent.click(select);
    await screen.findByRole("option", { name: "Deep House" });
    expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual(["All", "Deep House", "Tech House"]);
    expect(subs).toEqual([null]);
    await waitFor(() => expect(robots()).toBe("index,follow"));
  });

  it("choosing a sub-genre writes ?sub=, asks for that sub-genre and names the list after it; All clears it", async () => {
    houseHandlers();
    renderGenre("/genre/house");
    await screen.findByRole("link", { name: "Night Drive" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("combobox", { name: "Sub-genre" }));
    await user.click(await screen.findByRole("option", { name: "Deep House" }));

    expect(screen.getByTestId("search")).toHaveTextContent("?sub=house-deep-house");
    await waitFor(() => expect(screen.queryByRole("link", { name: "Night Drive" })).not.toBeInTheDocument());
    expect(screen.getByRole("link", { name: "Glass Rain" })).toBeInTheDocument();
    expect(screen.getByRole("list", { name: "Latest Deep House tracks" })).toBeInTheDocument();
    expect(subs).toEqual([null, "house-deep-house"]);
    const select = screen.getByRole("combobox", { name: "Sub-genre" });
    expect(select).toHaveTextContent("Deep House");
    expect(select).toHaveAttribute("data-active", "true");
    // The heading and the chart link stay the genre's: charts are per genre.
    expect(screen.getByRole("heading", { level: 1, name: "House" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /House Top 100/ })).toHaveAttribute("href", "/charts/genre-top-100?genre=house");
    await waitFor(() => expect(robots()).toBe("noindex,follow"));

    await user.click(select);
    await user.click(await screen.findByRole("option", { name: "All" }));
    expect(screen.getByTestId("search")).toHaveTextContent("");
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    await waitFor(() => expect(robots()).toBe("index,follow"));
  });

  it("opens narrowed from a link with ?sub=", async () => {
    houseHandlers();
    renderGenre("/genre/house?sub=house-deep-house");
    expect(await screen.findByRole("link", { name: "Glass Rain" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Night Drive" })).not.toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: "Sub-genre" })).toHaveTextContent("Deep House");
    expect(subs).toEqual(["house-deep-house"]);
    await waitFor(() => expect(robots()).toBe("noindex,follow"));
  });

  it("a sub-genre with no tracks says so, stays in the select and offers the way back", async () => {
    houseHandlers();
    renderGenre("/genre/house?sub=house-acid-house");
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.getByText("Nothing has been published in Acid House yet.")).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: "Sub-genre" })).toHaveTextContent("Acid House");
    await userEvent.click(screen.getByRole("button", { name: "Show all House tracks" }));
    expect(screen.getByTestId("search")).toHaveTextContent("");
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
  });

  it("has no Sub-genre select when the genre has no sub-genre with tracks", async () => {
    houseHandlers(SUBS.map((s) => ({ ...s, visibleTrackCount: 0 })));
    renderGenre("/genre/house");
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: "Sub-genre" })).not.toBeInTheDocument();
    cleanup();

    // The payload of a genre without sub-genres, and an older payload without the field, read the same.
    houseHandlers([]);
    renderGenre("/genre/house");
    expect(await screen.findByRole("link", { name: "Night Drive" })).toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: "Sub-genre" })).not.toBeInTheDocument();
    cleanup();
    renderAt("/genre/synthwave", "/genre/:slug", <GenrePage />);
    expect(await screen.findByText("No tracks yet")).toBeInTheDocument();
    expect(screen.getByText("Nothing has been published in Synthwave yet.")).toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: "Sub-genre" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Show all/ })).not.toBeInTheDocument();
  });

  it("says so when the sub-genre in the address isn't one of this genre's, with a link to the whole genre", async () => {
    houseHandlers();
    renderGenre("/genre/house?sub=techno-raw");
    expect(await screen.findByRole("heading", { name: "Sub-genre not found" })).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("That sub-genre isn't part of this genre.");
    expect(screen.getByRole("link", { name: "Show the whole genre" })).toHaveAttribute("href", "/genre/house");
    expect(screen.queryByRole("button", { name: "Try again" })).not.toBeInTheDocument();
    expect(screen.queryByRole("combobox", { name: "Sub-genre" })).not.toBeInTheDocument();
  });
});

describe("useSeoHead with a malformed payload", () => {
  it("leaves the head untouched instead of crashing the page", async () => {
    server.use(http.get(`${API}/public/seo/release/night-drive-ep`, () => HttpResponse.json([])));
    document.title = "Before";
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive EP" })).toBeInTheDocument();
    expect(document.title).toBe("Before");
    expect(document.head.querySelector("[data-seo-head]")).toBeNull();
  });
});
