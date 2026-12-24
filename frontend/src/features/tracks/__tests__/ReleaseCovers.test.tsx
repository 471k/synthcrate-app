import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, fireEvent, within } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import type { ReactElement } from "react";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { seoApi } from "@/features/seo/seoApi";
import { CoverArt } from "@/shared/components/CoverArt";
import { PublicReleasePage } from "@/features/tracks/components/PublicCatalogPages";
import { PublicTrackPage } from "@/features/tracks/components/PublicTrackPage";
import { PublicCreatorPage } from "@/features/public/components/PublicCreatorPage";

// D18 P4: release covers on the public pages and rows (CV6), and the shared CoverArt component.

const API = "http://localhost/api/v1";
const COVER = "https://cdn.test/images/releases/r1/cover/c.jpg";
const LONG_TITLE = "An Extremely Long Release Title That Keeps Going Well Past Any Reasonable Width For A Phone Screen";

const RELEASE = {
  id: "r1", title: "Night Drive EP", slug: "night-drive-ep", creatorName: "Ana Kola", creatorSlug: "ana", publishedAt: "2026-11-27T00:00:00Z",
  tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", durationMs: 185000, generatorName: "Suno" }],
  coverUrl: COVER,
};
const TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana",
  releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z",
  provenance: null,
  aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
  coverUrl: COVER,
};
const CREATOR = {
  id: "a1", name: "Ana Kola", slug: "ana", bio: null, profileImageUrl: null, headerImageUrl: null, socialLinks: [],
  tracks: [
    { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno", coverUrl: COVER },
    { id: "t2", title: "Glass Rain", slug: "glass-rain", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: null, coverUrl: null },
  ],
  releases: [
    { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", publishedAt: "2026-11-27T00:00:00Z", trackCount: 1, coverUrl: COVER },
    { id: "r2", title: "Glass Rain", slug: "glass-rain-single", publishedAt: "2026-11-20T00:00:00Z", trackCount: 1, coverUrl: null },
  ],
};

const server = setupServer(
  http.get(`${API}/public/seo/:type/:slug`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/releases/night-drive-ep`, () => HttpResponse.json(RELEASE)),
  http.get(`${API}/releases/bare`, () => HttpResponse.json({ ...RELEASE, slug: "bare", coverUrl: null })),
  http.get(`${API}/releases/long`, () => HttpResponse.json({ ...RELEASE, slug: "long", title: LONG_TITLE })),
  http.get(`${API}/tracks/night-drive`, () => HttpResponse.json(TRACK)),
  http.get(`${API}/creators/ana`, () => HttpResponse.json(CREATOR)),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

function renderAt(path: string, routePath: string, element: ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer, [seoApi.reducerPath]: seoApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware, seoApi.middleware),
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path={routePath} element={element} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("CoverArt", () => {
  it("shows the cover with a title-based alt, explicit size and lazy loading by default", () => {
    render(<CoverArt url={COVER} size="md" releaseTitle="Night Drive EP" />);
    const img = screen.getByRole("img", { name: "Cover of Night Drive EP" });
    expect(img).toHaveAttribute("src", COVER);
    expect(img).toHaveAttribute("width", "96");
    expect(img).toHaveAttribute("height", "96");
    expect(img).toHaveAttribute("loading", "lazy");
  });

  it("is decorative (empty alt) in rows where the title is already next to it", () => {
    const { container } = render(<CoverArt url={COVER} size="sm" />);
    const img = container.querySelector("img");
    expect(img).toHaveAttribute("alt", "");
    expect(img).toHaveAttribute("width", "40");
    expect(screen.queryByRole("img")).not.toBeInTheDocument();
  });

  it("shows the placeholder without a cover, named when a title is given and hidden otherwise", () => {
    const { rerender } = render(<CoverArt url={null} size="lg" releaseTitle="Night Drive EP" />);
    expect(screen.getByRole("img", { name: "Cover of Night Drive EP" })).toHaveAttribute("data-testid", "cover-placeholder");
    rerender(<CoverArt url={null} size="sm" />);
    expect(screen.getByTestId("cover-placeholder")).toHaveAttribute("aria-hidden", "true");
  });

  it("falls back to the placeholder when the image fails to load", () => {
    const { container } = render(<CoverArt url={COVER} size="sm" />);
    fireEvent.error(container.querySelector("img")!);
    expect(container.querySelector("img")).toBeNull();
    expect(screen.getByTestId("cover-placeholder")).toBeInTheDocument();
  });
});

describe("Public pages with release covers", () => {
  it("the release page shows its cover, loaded at once", async () => {
    renderAt("/release/night-drive-ep", "/release/:slug", <PublicReleasePage />);
    const img = await screen.findByRole("img", { name: "Cover of Night Drive EP" });
    expect(img).toHaveAttribute("src", COVER);
    expect(img).toHaveAttribute("loading", "eager");
  });

  it("the release page shows the placeholder without a cover", async () => {
    renderAt("/release/bare", "/release/:slug", <PublicReleasePage />);
    expect(await screen.findByRole("img", { name: "Cover of Night Drive EP" })).toHaveAttribute("data-testid", "cover-placeholder");
  });

  it("a long release title wraps beside the cover instead of pushing it off the row", async () => {
    renderAt("/release/long", "/release/:slug", <PublicReleasePage />);
    const heading = await screen.findByRole("heading", { level: 1, name: LONG_TITLE });
    expect(heading).toHaveClass("break-words");
    expect(heading.parentElement).toHaveClass("min-w-0");
  });

  it("the track page shows its release's cover, linking to the release", async () => {
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    const img = await screen.findByRole("img", { name: "Cover of Night Drive EP" });
    expect(img.closest("a")).toHaveAttribute("href", "/release/night-drive-ep");
  });

  it("the creator page shows covers on track rows and releases, and placeholders where there are none", async () => {
    renderAt("/artist/ana", "/artist/:slug", <PublicCreatorPage />);
    const releases = await screen.findByRole("list", { name: "Releases by Ana Kola" });
    const releaseItems = within(releases).getAllByRole("listitem");
    expect(within(releaseItems[0]).getByRole("link", { name: "Night Drive EP" })).toHaveAttribute("href", "/release/night-drive-ep");
    expect(releaseItems[0]).toHaveTextContent("2026 · 1 track");
    expect(releaseItems[0].querySelector("img")).toHaveAttribute("src", COVER);
    expect(within(releaseItems[1]).getByTestId("cover-placeholder")).toBeInTheDocument();

    const tracks = screen.getByRole("list", { name: "Tracks by Ana Kola" });
    const trackItems = within(tracks).getAllByRole("listitem");
    expect(trackItems[0].querySelector("img")).toHaveAttribute("alt", "");
    expect(within(trackItems[1]).getByTestId("cover-placeholder")).toBeInTheDocument();
  });
});
