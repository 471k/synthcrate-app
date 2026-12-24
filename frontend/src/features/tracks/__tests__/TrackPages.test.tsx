import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { artistsApi } from "@/features/artists/artistsApi";
import { seoApi } from "@/features/seo/seoApi";
import { PublicTrackPage } from "@/features/tracks/components/PublicTrackPage";
import { CreatorCatalogPage } from "@/features/tracks/components/CreatorCatalogPage";
import { AiGeneratorsAdminPage } from "@/features/tracks/components/AiGeneratorsAdminPage";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { v1Parts } from "./provenanceFixtures";

const API = "http://localhost/api/v1";
const TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana",
  releaseTitle: "Night Drive", releaseSlug: "night-drive", genreName: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z",
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: ["Edited"], disclosureText: null,
    summary: "Made with AI: Suno (v5). Fully AI. AI-generated vocals. Edited by a person.",
    parts: v1Parts("SyntheticVocals", ["Edited"]), classification: "FullyAi" },
  aiDetection: { state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92, instrumentalAiPercent: null, partialAnalysis: true, analyzedSeconds: 300, scannedAt: "2026-11-27T00:00:00Z", detectorVersion: "v4.3" },
};

let updates: unknown[] = [];
const server = setupServer(
  // Risk-areas P6: public pages read their head from the SEO payload; 404 here leaves the head untouched.
  http.get(`${API}/public/seo/:type/:slug`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/tracks/night-drive`, () => HttpResponse.json(TRACK)),
  http.get(`${API}/tracks/hidden`, () => HttpResponse.json({ status: 404, message: "Not found" }, { status: 404 })),
  http.get(`${API}/tracks/removed`, () => HttpResponse.json({ status: 410, message: "Gone" }, { status: 410 })),
  http.get(`${API}/tracks/deleted`, () => HttpResponse.json({ status: 410, message: "This track was deleted by its creator." }, { status: 410 })),
  http.get(`${API}/creator/releases`, () => HttpResponse.json({ items: [], totalCount: 0, page: 1, pageSize: 20 })),
  // SF4 (D29): My Tracks asks whether the creator is suspended (the suspended state has its own tests).
  http.get(`${API}/artists/me`, () => HttpResponse.json({ id: "a1", isSuspended: false })),
  http.get(`${API}/platform/ai-generators`, () => HttpResponse.json([
    { id: "g1", name: "Suno", slug: "suno", isOther: false, isActive: true, sortOrder: 10 },
    { id: "g2", name: "Other", slug: "other", isOther: true, isActive: true, sortOrder: 1000 },
  ])),
  http.get(`${API}/platform/attestation-wordings`, () => HttpResponse.json([
    { version: 0, text: "[PLACEHOLDER] text", isPlaceholder: true, effectiveFrom: "2026-11-27T00:00:00Z" },
  ])),
  http.put(`${API}/platform/ai-generators/g1`, async ({ request }) => {
    updates.push(await request.json());
    return HttpResponse.json({ id: "g1", name: "Suno", slug: "suno", isOther: false, isActive: false, sortOrder: 10 });
  }),
  http.post(`${API}/platform/attestation-wordings`, async ({ request }) => {
    updates.push(await request.json());
    return HttpResponse.json({ version: 1, text: "New text", isPlaceholder: false, effectiveFrom: "2026-11-29T00:00:00Z" });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); updates = []; });
afterAll(() => server.close());

function renderAt(path: string, routePath: string, element: React.ReactElement, role?: "listener" | "creator" | "admin") {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer, [seoApi.reducerPath]: seoApi.reducer, [artistsApi.reducerPath]: artistsApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware, seoApi.middleware, artistsApi.middleware),
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    ...(role ? { preloadedState: { auth: { user: { id: "u1", email: "x@example.com" }, token: "t", role } as any } } : {}),
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes><Route path={routePath} element={element} /></Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("PublicTrackPage", () => {
  it("shows the track with its provenance badge and panel", async () => {
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive" })).toBeInTheDocument();
    expect(screen.getByText("Made with AI: Suno")).toBeInTheDocument();
    const panel = screen.getByRole("region", { name: /how this track was made/i });
    expect(within(panel).getByText("Fully AI.")).toBeInTheDocument();
    expect(within(panel).getByText("Mixing and mastering").nextElementSibling).toHaveTextContent("Made by a person");
    expect(screen.getByText("Made with AI: Suno")).toHaveAttribute("title", TRACK.provenance.summary);
    expect(screen.getByText(/3:05/)).toBeInTheDocument();
  });

  it("renders inside the public catalog layout (UX1)", async () => {
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive" })).toBeInTheDocument();
    expect(document.querySelector("main#main-content")).not.toBeNull();
  });

  // D64: the facts are a list of names and values; D50: the genre's value holds the sub-genre when the track has one.
  const facts = async () => {
    await screen.findByRole("heading", { level: 1, name: "Night Drive" });
    const dl = screen.getByTestId("track-facts");
    return Array.from(dl.querySelectorAll("dt")).map((dt) => [dt.textContent, dt.nextElementSibling?.textContent]);
  };

  it("shows the genre with its sub-genre, the genre alone without one, and neither for a track with no genre", async () => {
    for (const [genre, value] of [
      [{ genreName: "House", subGenreName: "Deep House" }, "House › Deep House"],
      [{ genreName: "House", subGenreName: null }, "House"],
      [{ genreName: null }, undefined],
    ] as const) {
      server.use(http.get(`${API}/tracks/night-drive`, () => HttpResponse.json({ ...TRACK, ...genre })));
      renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
      expect((await facts()).find(([name]) => name === "Genre")?.[1]).toBe(value);
      cleanup();
    }
  });

  it("leaves out each fact the track doesn't have, and always links to its release", async () => {
    server.use(http.get(`${API}/tracks/night-drive`, () =>
      HttpResponse.json({ ...TRACK, genreName: "House", publishedAt: "2026-11-27T12:00:00Z" })));
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    expect((await facts()).map(([name]) => name)).toEqual(["Release", "Genre", "Released", "Length"]);
    cleanup();

    server.use(http.get(`${API}/tracks/night-drive`, () =>
      HttpResponse.json({ ...TRACK, genreName: null, publishedAt: null, durationMs: null })));
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    expect(await facts()).toEqual([["Release", TRACK.releaseTitle]]);
    expect(within(screen.getByTestId("track-facts")).getByRole("link", { name: TRACK.releaseTitle })).toHaveAttribute("href", `/release/${TRACK.releaseSlug}`);
  });

  it("gives a long title smaller letters, and never cuts it", async () => {
    const title = "An Uncommonly Long Title For A Piece About Counterrevolutionaries And Rain";
    server.use(http.get(`${API}/tracks/night-drive`, () => HttpResponse.json({ ...TRACK, title })));
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    const heading = await screen.findByRole("heading", { level: 1, name: title });
    expect(heading).toHaveClass("break-words", "text-[1.75rem]", "page-lg:text-[2.5rem]");
    expect(heading).not.toHaveClass("truncate");
  });

  describe("sharing (D64)", () => {
    const URL_OF_TRACK = `${SITE_URL}/track/night-drive`;
    afterEach(() => { Reflect.deleteProperty(navigator, "share"); });

    it("offers Share where the browser can share, and shares the track's own address", async () => {
      const share = vi.fn().mockResolvedValue(undefined);
      Object.defineProperty(navigator, "share", { configurable: true, value: share });
      renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
      await userEvent.setup().click(await screen.findByRole("button", { name: "Share" }));
      expect(share).toHaveBeenCalledWith({ title: "Night Drive", url: URL_OF_TRACK });
      expect(screen.queryByRole("button", { name: "Copy link" })).not.toBeInTheDocument();
    });

    it("offers Copy link elsewhere, and copies the same address", async () => {
      const user = userEvent.setup();
      const writeText = vi.spyOn(navigator.clipboard, "writeText").mockResolvedValue(undefined);
      renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
      await user.click(await screen.findByRole("button", { name: "Copy link" }));
      expect(writeText).toHaveBeenCalledWith(URL_OF_TRACK);
      expect(screen.queryByRole("button", { name: "Share" })).not.toBeInTheDocument();
    });
  });

  it("points each of the listener tour's track-page steps at one element", async () => {
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />);
    await screen.findByRole("heading", { level: 1, name: "Night Drive" });
    for (const anchor of ["listener-report-button", "listener-provenance-lines", "listener-ai-score", "listener-provenance-badge"]) {
      expect(document.querySelectorAll(`[data-tour="${anchor}"]`), anchor).toHaveLength(1);
    }
  });

  // D50 GS7b: an admin changes a published track's genre on the track's own page; the public page links there.
  it("gives an admin a link to manage the track, and nobody else", async () => {
    renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />, "admin");
    const manage = await screen.findByRole("link", { name: "Manage this track" });
    expect(manage).toHaveAttribute("href", "/creator/tracks/t1");
    expect(manage.className).toContain("min-h-11");
    cleanup();

    for (const role of [undefined, "listener", "creator"] as const) {
      renderAt("/track/night-drive", "/track/:slug", <PublicTrackPage />, role);
      expect(await screen.findByRole("heading", { level: 1, name: "Night Drive" })).toBeInTheDocument();
      expect(screen.queryByRole("link", { name: "Manage this track" })).not.toBeInTheDocument();
      cleanup();
    }
  });

  it("says not found for a track that isn't public", async () => {
    renderAt("/track/hidden", "/track/:slug", <PublicTrackPage />);
    expect(await screen.findByRole("heading", { name: /track not found/i })).toBeInTheDocument();
  });

  it("says removed for a taken-down track (410)", async () => {
    renderAt("/track/removed", "/track/:slug", <PublicTrackPage />);
    expect(await screen.findByRole("heading", { name: /was removed/i })).toBeInTheDocument();
  });

  it("says deleted, not taken down, for a track its creator deleted (410, D19)", async () => {
    renderAt("/track/deleted", "/track/:slug", <PublicTrackPage />);
    expect(await screen.findByRole("heading", { name: "This track was deleted" })).toBeInTheDocument();
    expect(screen.getByText("Its creator deleted it, so it's no longer available.")).toBeInTheDocument();
  });
});

describe("CreatorCatalogPage", () => {
  it("shows the empty state", async () => {
    renderAt("/creator/tracks", "/creator/tracks", <CreatorCatalogPage />);
    expect(await screen.findByText("No releases yet")).toBeInTheDocument();
  });

  it("shows an error with a retry", async () => {
    server.use(http.get(`${API}/creator/releases`, () => new HttpResponse(null, { status: 500 })));
    renderAt("/creator/tracks", "/creator/tracks", <CreatorCatalogPage />);
    expect(await screen.findByText(/could not be loaded/i)).toBeInTheDocument();
  });

  // SF2 (D29): every row has a visible next step, named by what's left to do.
  it("gives each track row an Upload audio or Manage action that opens the track", async () => {
    const NOW = "2026-12-03T10:00:00Z";
    const track = (id: string, title: string, status: string) => ({
      id, releaseId: "r1", title, slug: id, status, genreId: null, publishedAt: null, createdAt: NOW, updatedAt: NOW,
      originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null,
    });
    server.use(http.get(`${API}/creator/releases`, () => HttpResponse.json({
      items: [{
        release: { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, coverUrl: null, deleteBlockedReason: null },
        tracks: [track("t1", "Night Drive", "Uploaded"), track("t2", "Glass Rain", "Processed"), track("t3", "Dust", "Published")],
      }],
      totalCount: 1, page: 1, pageSize: 20,
    })));
    renderAt("/creator/tracks", "/creator/tracks", <CreatorCatalogPage />);

    const upload = await screen.findByRole("link", { name: "Upload audio for Night Drive" });
    expect(upload).toHaveTextContent("Upload audio");
    expect(upload).toHaveAttribute("href", "/creator/tracks/t1");
    expect(upload).toHaveClass("min-h-11");
    const manage = screen.getByRole("link", { name: "Manage Glass Rain" });
    expect(manage).toHaveTextContent("Manage");
    expect(manage).toHaveAttribute("href", "/creator/tracks/t2");
    expect(screen.getByRole("link", { name: "Manage Dust" })).toHaveAttribute("href", "/creator/tracks/t3");
    expect(screen.queryByRole("link", { name: /Upload audio for (Glass Rain|Dust)/ })).not.toBeInTheDocument();
    // The title stays a link too.
    expect(screen.getByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/creator/tracks/t1");
  });
});

describe("AiGeneratorsAdminPage", () => {
  it("asks before removing a generator; cancel sends nothing, confirm sends it", async () => {
    const user = userEvent.setup();
    renderAt("/platform/ai-provenance", "/platform/ai-provenance", <AiGeneratorsAdminPage />);
    await user.click(await screen.findByRole("button", { name: /remove from list/i }));
    await user.click(await screen.findByRole("button", { name: /keep it/i }));
    expect(updates).toHaveLength(0);

    await user.click(screen.getByRole("button", { name: /remove from list/i }));
    await user.click(await screen.findByRole("button", { name: /^remove$/i }));
    await waitFor(() => expect(updates).toHaveLength(1));
    expect(updates[0]).toMatchObject({ isActive: false });
  });

  // Small-fixes P3 (WCAG 2.4.3): the dialogs open from a row button and a form submit, not a trigger, so the page
  // returns focus itself.
  it("returns focus to the row button when the remove dialog closes", async () => {
    const user = userEvent.setup();
    renderAt("/platform/ai-provenance", "/platform/ai-provenance", <AiGeneratorsAdminPage />);
    const opener = await screen.findByRole("button", { name: /remove from list/i });

    await user.click(opener);
    await user.click(await screen.findByRole("button", { name: /keep it/i }));
    await waitFor(() => expect(opener).toHaveFocus());

    await user.click(opener);
    await user.click(await screen.findByRole("button", { name: /^remove$/i }));
    await waitFor(() => expect(updates).toHaveLength(1));
    // Focus is back on the row's button (it may re-render as "Put back"), never lost to the page.
    await waitFor(() => expect(document.activeElement?.closest("li")).toHaveTextContent("Suno"));
    expect(document.activeElement?.tagName).toBe("BUTTON");
    expect(document.activeElement).not.toBe(document.body);
  });

  it("returns focus from the publish dialog to the button, or to the field after a publish", async () => {
    const user = userEvent.setup();
    renderAt("/platform/ai-provenance", "/platform/ai-provenance", <AiGeneratorsAdminPage />);
    const field = await screen.findByLabelText(/new wording/i);
    await user.type(field, "New text");
    const publish = screen.getByRole("button", { name: /publish new version/i });

    await user.click(publish);
    await user.click(await screen.findByRole("button", { name: /^cancel$/i }));
    await waitFor(() => expect(publish).toHaveFocus());

    await user.click(publish);
    await user.click(await screen.findByRole("button", { name: /^publish$/i }));
    await waitFor(() => expect(updates).toHaveLength(1));
    // The button is disabled once the field is cleared, so focus goes to the field.
    await waitFor(() => expect(field).toHaveFocus());
    expect(document.activeElement).not.toBe(document.body);
  });

  it("marks placeholder wording and keeps Other on the list", async () => {
    renderAt("/platform/ai-provenance", "/platform/ai-provenance", <AiGeneratorsAdminPage />);
    expect(await screen.findByText(/placeholder, legal wording pending/i)).toBeInTheDocument();
    expect(screen.getByText(/always on the list/i)).toBeInTheDocument();
  });
});
