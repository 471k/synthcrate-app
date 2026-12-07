import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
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
