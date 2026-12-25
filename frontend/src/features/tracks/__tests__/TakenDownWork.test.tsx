import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { accountApi } from "@/features/account/accountApi";
import authReducer from "@/features/auth/authSlice";
import { artistsApi } from "@/features/artists/artistsApi";
import { tracksApi } from "@/features/tracks/tracksApi";
import { filesApi } from "@/shared/api/filesApi";
import { CreatorCatalogPage } from "@/features/tracks/components/CreatorCatalogPage";
import { CreatorTrackPage } from "@/features/tracks/components/CreatorTrackPage";
import type { Role } from "@/shared/types/roles";

// PD75 (a): a release taken down by moderation, and its tracks, are read-only for the owner: the views show the work
// with a notice and a link to Moderation notices, and offer no edit, cover, add-track, upload or publish controls. A
// 409 that is reached anyway shows the server's message. Work that isn't taken down keeps its controls.
vi.mock("@/features/billing/useSubscriptionGuard", () => ({
  useSubscriptionGuard: () => ({ isReadOnly: false, cause: null, status: undefined }),
}));
vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn(), info: vi.fn() } }));

const API = "http://localhost/api/v1";
const NOW = "2026-12-05T10:00:00Z";
const LOCK_MESSAGE = "This release was taken down by moderation, so it can't be changed. You can appeal the decision from Moderation notices.";
const ME = {
  id: "a1", userId: "u-maria", firstName: "Maria", lastName: "Silva", email: "maria@example.com", isActive: true, avatarUrl: null,
  slug: "maria-silva", createdAt: NOW, updatedAt: NOW, bio: null, profileImageUrl: null, headerImageUrl: null, isSuspended: false,
};
function track(id: string, releaseId: string, title: string, status: string, lockedByModeration: boolean) {
  return {
    id, releaseId, title, slug: id, status, genreId: "g-house", subGenreId: null, publishedAt: null, createdAt: NOW, updatedAt: NOW, originalBytes: 1000,
    originalContentType: "audio/flac", failureReason: null, inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null,
    lockedByModeration,
  };
}
const DOWN_RELEASE = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "TakenDown", publishedAt: NOW, createdAt: NOW, updatedAt: NOW, coverUrl: "https://img.test/c.jpg", deleteBlockedReason: "Under moderation." };
const OPEN_RELEASE = { id: "r2", title: "Glass Rain", slug: "glass-rain", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, coverUrl: null, deleteBlockedReason: null };
const LOCKED = track("t1", "r1", "Night Drive", "Processed", true);
const OPEN = track("t2", "r2", "Glass Rain", "Processed", false);
const PROVENANCE = {
  trackId: "t1",
  provenance: {
    generatorId: "g1", generatorName: "Suno", generatorIsOther: false, generatorVersion: "v5", otherGeneratorName: null,
    parts: [
      { part: "Composition", mode: "AiGenerated", toolName: null }, { part: "Lyrics", mode: "NotApplicable", toolName: null },
      { part: "Vocals", mode: "NotApplicable", toolName: null }, { part: "Instrumentation", mode: "AiGenerated", toolName: null },
      { part: "PostProduction", mode: "AiGenerated", toolName: null },
    ],
    generatorPlan: "Pro", downloadChannel: "GeneratorWebsite", downloadChannelOther: null, attestationVersion: 0, attestedAt: NOW,
  },
  currentAttestation: { version: 0, text: "[PLACEHOLDER] I confirm.", isPlaceholder: true, effectiveFrom: NOW },
  attestationIsCurrent: true,
};
const DETECTION = {
  public: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
  hiddenByAdmin: false, latestStatus: null, latestFailureCode: null, probabilityAi: null, confidence: null, declaredGenerator: null,
  declaredVocals: null, reviewRequestOpen: false, hasCompletedScan: false, nextRescanDue: null,
};

const GENRES = { items: [{ id: "g-house", name: "House", slug: "house", isActive: true, visibleTrackCount: 0, subGenres: [] }] };
const server = setupServer(
  http.get(`${API}/catalog/genres`, () => HttpResponse.json(GENRES)),
  http.get(`${API}/artists/me`, () => HttpResponse.json(ME)),
  http.get(`${API}/creator/releases`, () => HttpResponse.json({
    items: [{ release: DOWN_RELEASE, tracks: [LOCKED] }, { release: OPEN_RELEASE, tracks: [OPEN] }], totalCount: 2, page: 1, pageSize: 20,
  })),
  http.get(`${API}/creator/tracks/:id`, ({ params }) => HttpResponse.json(params.id === "t1" ? LOCKED : OPEN)),
  http.get(`${API}/creator/tracks/:id/provenance`, ({ params }) => HttpResponse.json({ ...PROVENANCE, trackId: params.id })),
  http.get(`${API}/ai-generators`, () => HttpResponse.json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])),
  http.get(`${API}/creator/tracks/:id/ai-detection`, () => HttpResponse.json(DETECTION)),
  http.get(`${API}/creator/tracks/:id/stats`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/creator/upload-quota`, () => HttpResponse.json({ tier: "New", uploadsPerDayResetsAt: null, items: [] })),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

function renderAt(path: string, role: Role = "creator") {
  const store = configureStore({
    reducer: {
      auth: authReducer,
      [artistsApi.reducerPath]: artistsApi.reducer,
      [tracksApi.reducerPath]: tracksApi.reducer,
      [filesApi.reducerPath]: filesApi.reducer,
      [accountApi.reducerPath]: accountApi.reducer,
    },
    middleware: (gd) => gd().concat(artistsApi.middleware, tracksApi.middleware, filesApi.middleware, accountApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u-maria", email: "x@example.com" }, token: "t", role } as any,
    },
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/creator/tracks" element={<CreatorCatalogPage />} />
          <Route path="/creator/tracks/:id" element={<CreatorTrackPage />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

/** The release card: the closest card around the release's title. */
function card(title: string): HTMLElement {
  const heading = screen.getByText(title, { selector: "h3, [class*='font-semibold'], div" });
  return heading.closest("[class*='rounded']") as HTMLElement;
}

describe("PD75: a taken-down release on My Tracks", () => {
  it("shows its cover and tracks with the notice, and no cover, add-track or manage controls", async () => {
    renderAt("/creator/tracks");
    const notice = await screen.findByText(/This release was taken down by moderation, so it can't be changed\./);
    const down = card("Night Drive EP");
    expect(down).toContainElement(notice);
    expect(within(down).getByRole("link", { name: "Moderation notices" })).toHaveAttribute("href", "/creator/moderation");
    expect(within(down).getByRole("img", { name: /Night Drive EP/ })).toBeInTheDocument();
    expect(within(down).queryByRole("button", { name: /Upload cover/ })).not.toBeInTheDocument();
    expect(within(down).queryByRole("button", { name: /Remove cover/ })).not.toBeInTheDocument();
    expect(within(down).queryByLabelText("New track title")).not.toBeInTheDocument();
    expect(within(down).getByRole("link", { name: "View Night Drive" })).toHaveAttribute("href", "/creator/tracks/t1");
  });

  it("leaves a release that isn't taken down as it was", async () => {
    renderAt("/creator/tracks");
    await screen.findByText(/This release was taken down by moderation/);
    const open = card("Glass Rain");
    expect(within(open).queryByText(/taken down by moderation/)).not.toBeInTheDocument();
    expect(within(open).getByRole("button", { name: "Upload cover for Glass Rain" })).toBeInTheDocument();
    expect(within(open).getByLabelText("New track title")).toBeInTheDocument();
    expect(within(open).getByRole("link", { name: "Manage Glass Rain" })).toBeInTheDocument();
  });
});

describe("PD75: a locked track's page", () => {
  it("shows the work read-only: the notice, disabled provenance, no audio upload and no publishing", async () => {
    renderAt("/creator/tracks/t1");
    expect(await screen.findByRole("heading", { level: 1, name: "Night Drive" })).toBeInTheDocument();
    const notice = screen.getByText(/This track, or its release, was taken down by moderation/).closest("[role='status']") as HTMLElement;
    expect(within(notice).getByRole("link", { name: "Moderation notices" })).toHaveAttribute("href", "/creator/moderation");

    const generator = await screen.findByLabelText("AI generator");
    expect(generator).toBeDisabled();
    expect(generator.closest("fieldset")).toHaveAttribute("aria-describedby", notice.id);
    expect(screen.queryByRole("button", { name: "Save provenance" })).not.toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Audio" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Publish track" })).not.toBeInTheDocument();
    // D50: the genre shows read-only too, pointing at the same notice.
    const genre = await screen.findByLabelText("Genre");
    expect(genre).toBeDisabled();
    expect(genre).toHaveValue("g-house");
    expect(genre.getAttribute("aria-describedby") ?? "").toContain(notice.id);
    expect(screen.queryByRole("button", { name: "Save genre" })).not.toBeInTheDocument();
  });

  it("an unlocked track keeps its controls, and a 409 reached anyway shows the server's message", async () => {
    server.use(http.post(`${API}/creator/tracks/t2/publish`, () => HttpResponse.json({ message: LOCK_MESSAGE }, { status: 409 })));
    const user = userEvent.setup();
    renderAt("/creator/tracks/t2");
    expect(await screen.findByRole("heading", { level: 1, name: "Glass Rain" })).toBeInTheDocument();
    expect(screen.queryByText(/taken down by moderation/)).not.toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Save provenance" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Audio" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Publish track" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(LOCK_MESSAGE);
  });
});
