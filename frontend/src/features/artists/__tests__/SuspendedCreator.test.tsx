import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, within, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { accountApi } from "@/features/account/accountApi";
import authReducer from "@/features/auth/authSlice";
import { artistsApi, type ArtistResponse } from "@/features/artists/artistsApi";
import { tracksApi } from "@/features/tracks/tracksApi";
import { filesApi } from "@/shared/api/filesApi";
import { socialApi } from "@/features/social/socialApi";
import { ArtistDetailPage } from "@/features/artists/components/ArtistDetailPage";
import { CreatorCatalogPage } from "@/features/tracks/components/CreatorCatalogPage";
import { CreatorTrackPage } from "@/features/tracks/components/CreatorTrackPage";
import { SUSPENDED_NOTICE_ID } from "@/features/artists/suspendedCreator";
import type { Role } from "@/shared/types/roles";

// SF3/SF4 (D29): a suspended creator sees a read-only state on My Tracks, a track's page and their profile editor: a
// banner, and every write control disabled and described by it. Not suspended: no banner, controls enabled.
vi.mock("@/features/billing/useSubscriptionGuard", () => ({
  useSubscriptionGuard: () => ({ isReadOnly: false, cause: null, status: undefined }),
}));
vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn(), info: vi.fn() } }));

const API = "http://localhost/api/v1";
const NOW = "2026-12-03T10:00:00Z";
const ME: ArtistResponse = {
  id: "a1", userId: "u-maria", firstName: "Maria", lastName: "Silva", email: "maria@example.com", isActive: true,
  avatarUrl: null, slug: "maria-silva", createdAt: NOW, updatedAt: NOW, bio: null, profileImageUrl: "https://img.test/p.jpg", headerImageUrl: null,
};
const TRACK = {
  id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Uploaded", genreId: null, publishedAt: null, createdAt: NOW, updatedAt: NOW,
  originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null,
};
const RELEASE = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, coverUrl: "https://img.test/c.jpg", deleteBlockedReason: null };
const SCORED = {
  state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92,
  instrumentalAiPercent: 40, partialAnalysis: true, analyzedSeconds: 300, scannedAt: NOW, detectorVersion: "v4.3",
};

let suspended: boolean | null = true;
let meCalls = 0;
const GENRES = { items: [{ id: "g-house", name: "House", slug: "house", isActive: true, visibleTrackCount: 0, subGenres: [] }] };
const server = setupServer(
  http.get(`${API}/catalog/genres`, () => HttpResponse.json(GENRES)),
  http.get(`${API}/artists/me`, () => { meCalls++; return HttpResponse.json({ ...ME, isSuspended: suspended }); }),
  http.get(`${API}/artists/a1`, () => HttpResponse.json(ME)),
  http.get(`${API}/artists/a1/social`, () => HttpResponse.json([])),
  http.get(`${API}/creator/releases`, () => HttpResponse.json({ items: [{ release: RELEASE, tracks: [TRACK] }], totalCount: 1, page: 1, pageSize: 20 })),
  http.get(`${API}/creator/tracks/t1`, () => HttpResponse.json(TRACK)),
  http.get(`${API}/creator/tracks/t1/provenance`, () => HttpResponse.json({ trackId: "t1", provenance: null,
    currentAttestation: { version: 0, text: "[PLACEHOLDER] I confirm.", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false })),
  http.get(`${API}/ai-generators`, () => HttpResponse.json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])),
  http.get(`${API}/creator/tracks/t1/ai-detection`, () => HttpResponse.json({
    public: SCORED, hiddenByAdmin: false, latestStatus: "Completed", latestFailureCode: null, probabilityAi: 97.4, confidence: 91.6,
    declaredGenerator: "Suno", declaredVocals: "SyntheticVocals", reviewRequestOpen: false, hasCompletedScan: true, nextRescanDue: NOW })),
  http.get(`${API}/creator/upload-quota`, () => HttpResponse.json({ tier: "New", uploadsPerDayResetsAt: null, items: [] })),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); suspended = true; meCalls = 0; });
afterAll(() => server.close());

function renderAt(path: string, role: Role = "creator", userId = "u-maria") {
  const store = configureStore({
    reducer: {
      auth: authReducer,
      [artistsApi.reducerPath]: artistsApi.reducer,
      [tracksApi.reducerPath]: tracksApi.reducer,
      [filesApi.reducerPath]: filesApi.reducer,
      [socialApi.reducerPath]: socialApi.reducer,
      [accountApi.reducerPath]: accountApi.reducer,
    },
    middleware: (gd) => gd().concat(artistsApi.middleware, tracksApi.middleware, filesApi.middleware, socialApi.middleware, accountApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: userId, email: "x@example.com" }, token: "t", role } as any,
    },
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/creator/tracks" element={<CreatorCatalogPage />} />
          <Route path="/creator/tracks/:id" element={<CreatorTrackPage />} />
          <Route path="/artists/:id" element={<ArtistDetailPage />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

/** Disabled with the explanation: a Button keeps focus (aria-disabled), a field is natively disabled; both point at the banner. */
function expectLocked(el: HTMLElement) {
  expect(el.getAttribute("aria-describedby") ?? "").toContain(SUSPENDED_NOTICE_ID);
  if (el.tagName === "BUTTON") expect(el).toHaveAttribute("aria-disabled", "true");
  else expect(el).toBeDisabled();
}

/** For the "not suspended" cases: wait until /artists/me has answered, so a missing lock is not a race. */
async function meAnswered() {
  await waitFor(() => expect(meCalls).toBeGreaterThan(0));
  await new Promise((resolve) => setTimeout(resolve, 50));
}

async function banner() {
  const notice = await screen.findByText(/Your creator account is suspended/);
  return notice.closest(`#${SUSPENDED_NOTICE_ID}`) as HTMLElement;
}

describe("Suspended creator: My Tracks", () => {
  it("shows the banner and locks every write control, but rows still open", async () => {
    renderAt("/creator/tracks");
    const notice = await banner();
    expect(notice).toHaveAttribute("role", "status");
    expect(within(notice).getByRole("link", { name: "Moderation notices" })).toHaveAttribute("href", "/creator/moderation");

    expectLocked(screen.getByLabelText("Release title"));
    expectLocked(screen.getByRole("button", { name: "Create release" }));
    expectLocked(screen.getByLabelText("New track title"));
    expectLocked(screen.getByRole("button", { name: "Add track" }));
    expectLocked(screen.getByRole("button", { name: "Upload cover for Night Drive EP" }));
    expectLocked(screen.getByRole("button", { name: "Remove cover of Night Drive EP" }));
    expectLocked(screen.getByRole("button", { name: "Delete release Night Drive EP" }));
    // Reading stays open: the track's page explains the state again.
    expect(screen.getByRole("link", { name: "Upload audio for Night Drive" })).toHaveAttribute("href", "/creator/tracks/t1");
  });

  it("a locked Delete release doesn't open its confirmation", async () => {
    const user = userEvent.setup();
    renderAt("/creator/tracks");
    await banner();
    await user.click(screen.getByRole("button", { name: "Delete release Night Drive EP" }));
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
  });

  it("shows no banner and no locks when the creator isn't suspended", async () => {
    suspended = false;
    renderAt("/creator/tracks");
    await meAnswered();
    expect(await screen.findByRole("button", { name: "Delete release Night Drive EP" })).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(/Your creator account is suspended/)).not.toBeInTheDocument();
    expect(screen.getByLabelText("Release title")).toBeEnabled();
    expect(screen.getByLabelText("Release title")).not.toHaveAttribute("aria-describedby");
  });
});

describe("Suspended creator: track page", () => {
  it("shows the banner and locks upload, provenance, publish, delete and the review request", async () => {
    renderAt("/creator/tracks/t1");
    await banner();
    expectLocked(await screen.findByLabelText("Choose an audio file"));
    const fieldset = (await screen.findByLabelText("AI generator")).closest("fieldset") as HTMLElement;
    expectLocked(fieldset);
    expect(screen.getByLabelText("AI generator")).toBeDisabled();
    expectLocked(screen.getByRole("button", { name: "Save provenance" }));
    // D50: the genre field and its Save button are locked like the rest.
    expectLocked(await screen.findByLabelText("Genre"));
    expectLocked(screen.getByRole("button", { name: "Save genre" }));
    expectLocked(screen.getByRole("button", { name: "Publish track" }));
    expectLocked(screen.getByRole("button", { name: "Delete track" }));
    expectLocked(await screen.findByRole("button", { name: "Ask for a review" }));
  });

  it("isn't locked when the creator isn't suspended", async () => {
    suspended = false;
    renderAt("/creator/tracks/t1");
    await meAnswered();
    expect(await screen.findByLabelText("Choose an audio file")).toBeEnabled();
    expect(await screen.findByLabelText("AI generator")).toBeEnabled();
    expect(await screen.findByLabelText("Genre")).toBeEnabled();
    expect(await screen.findByRole("button", { name: "Ask for a review" })).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(/Your creator account is suspended/)).not.toBeInTheDocument();
  });
});

describe("Suspended creator: profile editor", () => {
  it("shows the banner on the owner's profile and locks Edit and the image editors", async () => {
    const user = userEvent.setup();
    renderAt("/artists/a1");
    await banner();
    const edit = screen.getByRole("button", { name: /edit/i });
    expectLocked(edit);
    expectLocked(screen.getByRole("button", { name: "Upload photo" }));
    expectLocked(screen.getByRole("button", { name: "Upload header" }));
    expectLocked(screen.getByRole("button", { name: "Remove" }));
    await user.click(edit);
    expect(screen.queryByRole("heading", { name: "Edit profile" })).not.toBeInTheDocument();
  });

  it("an admin on a suspended creator's profile isn't locked (the server lets admins act)", async () => {
    renderAt("/artists/a1", "admin", "u-admin");
    expect(await screen.findByRole("button", { name: /edit/i })).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(/Your creator account is suspended/)).not.toBeInTheDocument();
  });

  it("an owner who isn't suspended gets no banner", async () => {
    suspended = null;
    renderAt("/artists/a1");
    await meAnswered();
    expect(await screen.findByRole("button", { name: /edit/i })).not.toHaveAttribute("aria-disabled");
    expect(screen.queryByText(/Your creator account is suspended/)).not.toBeInTheDocument();
  });
});
