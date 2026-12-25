import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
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
import { playsApi } from "@/features/plays/playsApi";
import { filesApi } from "@/shared/api/filesApi";
import { CreatorCatalogPage } from "@/features/tracks/components/CreatorCatalogPage";
import { CreatorTrackPage } from "@/features/tracks/components/CreatorTrackPage";
import type { Role } from "@/shared/types/roles";

// D50 P3: a creator chooses a genre (a family) and optionally one of its sub-genres on the track's page. A genre is
// required to publish (GS6); every save sends the title with both values (GS7); after the first publish a creator fills
// what is empty and nothing else, an admin changes anything (GS7b); My Tracks reminds about published tracks with no
// genre (GS8).
vi.mock("@/features/billing/useSubscriptionGuard", () => ({
  useSubscriptionGuard: () => ({ isReadOnly: false, cause: null, status: undefined }),
}));
vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn(), info: vi.fn() } }));

const API = "http://localhost/api/v1";
const NOW = "2026-12-07T10:00:00Z";
const ME = {
  id: "a1", userId: "u-maria", firstName: "Maria", lastName: "Silva", email: "maria@example.com", isActive: true, avatarUrl: null,
  slug: "maria-silva", createdAt: NOW, updatedAt: NOW, bio: null, profileImageUrl: null, headerImageUrl: null, isSuspended: false,
};
const GENRES = {
  items: [
    { id: "g-ambient", name: "Ambient / Experimental", slug: "ambient-experimental", isActive: true, visibleTrackCount: 0, subGenres: [] },
    {
      id: "g-house", name: "House", slug: "house", isActive: true, visibleTrackCount: 2,
      subGenres: [
        { id: "s-deep", name: "Deep House", slug: "house-deep-house", isActive: true },
        { id: "s-old", name: "Old House", slug: "house-old-house", isActive: false },
        { id: "s-tech", name: "Tech House", slug: "house-tech-house", isActive: true },
      ],
    },
    { id: "g-retired", name: "Retired", slug: "retired", isActive: false, visibleTrackCount: 0, subGenres: [] },
    {
      id: "g-techno", name: "Techno", slug: "techno", isActive: true, visibleTrackCount: 0,
      subGenres: [{ id: "s-hard", name: "Hard Techno", slug: "techno-hard-techno", isActive: true }],
    },
  ],
};

interface TrackFixture {
  id: string; releaseId: string; title: string; slug: string; status: string; genreId: string | null; subGenreId: string | null;
  publishedAt: string | null; createdAt: string; updatedAt: string; originalBytes: number; originalContentType: string;
  failureReason: null; inspectionPending: boolean; publishBlockedReason: null; deleteBlockedReason: null; lockedByModeration: boolean;
}
function track(over: Partial<TrackFixture> = {}): TrackFixture {
  return {
    id: "t1", releaseId: "r1", title: "Glass Rain", slug: "glass-rain", status: "Processed", genreId: null, subGenreId: null,
    publishedAt: null, createdAt: NOW, updatedAt: NOW, originalBytes: 1000, originalContentType: "audio/flac", failureReason: null,
    inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null, lockedByModeration: false, ...over,
  };
}
const published = (over: Partial<TrackFixture> = {}) => track({ status: "Published", publishedAt: NOW, ...over });

const PROVENANCE = { trackId: "t1", provenance: null, currentAttestation: { version: 0, text: "[PLACEHOLDER] I confirm.", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false };
const DETECTION = {
  public: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
  hiddenByAdmin: false, latestStatus: null, latestFailureCode: null, probabilityAi: null, confidence: null, declaredGenerator: null,
  declaredVocals: null, reviewRequestOpen: false, hasCompletedScan: false, nextRescanDue: null,
};

let current: TrackFixture = track();
let puts: unknown[] = [];
let genreCalls = 0;

const server = setupServer(
  http.get(`${API}/artists/me`, () => HttpResponse.json(ME)),
  http.get(`${API}/catalog/genres`, () => { genreCalls += 1; return HttpResponse.json(GENRES); }),
  http.get(`${API}/creator/tracks/:id`, () => HttpResponse.json(current)),
  http.put(`${API}/creator/tracks/:id`, async ({ request }) => {
    const body = (await request.json()) as { title: string; genreId: string | null; subGenreId: string | null };
    puts.push(body);
    current = { ...current, title: body.title, genreId: body.genreId, subGenreId: body.subGenreId };
    return HttpResponse.json(current);
  }),
  http.get(`${API}/creator/tracks/:id/provenance`, () => HttpResponse.json(PROVENANCE)),
  http.get(`${API}/ai-generators`, () => HttpResponse.json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])),
  http.get(`${API}/creator/tracks/:id/ai-detection`, () => HttpResponse.json(DETECTION)),
  http.get(`${API}/creator/tracks/:id/stats`, () => HttpResponse.json({ message: "Not found" }, { status: 404 })),
  http.get(`${API}/creator/upload-quota`, () => HttpResponse.json({ tier: "New", uploadsPerDayResetsAt: null, items: [] })),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); current = track(); puts = []; genreCalls = 0; });
afterAll(() => server.close());

function renderAt(path: string, role: Role = "creator") {
  const store = configureStore({
    reducer: {
      auth: authReducer,
      [artistsApi.reducerPath]: artistsApi.reducer,
      [tracksApi.reducerPath]: tracksApi.reducer,
      [playsApi.reducerPath]: playsApi.reducer,
      [filesApi.reducerPath]: filesApi.reducer,
      [accountApi.reducerPath]: accountApi.reducer,
    },
    middleware: (gd) => gd().concat(artistsApi.middleware, tracksApi.middleware, playsApi.middleware, filesApi.middleware, accountApi.middleware),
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

const genreField = () => screen.findByLabelText("Genre") as Promise<HTMLSelectElement>;
const optionTexts = (select: HTMLSelectElement) => Array.from(select.options).map((o) => o.textContent);

describe("Track details: the genre and sub-genre of a track that isn't published yet", () => {
  it("lists the active genres in the order the list gives them, with the helper texts and the Contact link", async () => {
    renderAt("/creator/tracks/t1");

    const genre = await genreField();
    expect(screen.getByRole("heading", { name: "Track details" })).toBeInTheDocument();
    expect(optionTexts(genre)).toEqual(["Choose a genre", "Ambient / Experimental", "House", "Techno"]); // "Retired" is switched off
    expect(genre).toHaveValue("");
    expect(genre).toHaveAccessibleDescription(expect.stringContaining("Required to publish."));
    expect(screen.getByText(/Don't see your genre\? Tell us through/)).toBeInTheDocument();
    const form = genre.closest("form") as HTMLElement;
    expect(within(form).getByRole("link", { name: "Contact" })).toHaveAttribute("href", "/contact");
    // No family chosen: no sub-genre field.
    expect(screen.queryByLabelText("Sub-genre")).not.toBeInTheDocument();
  });

  it("offers the chosen family's active sub-genres, and hides the field for a family that has none", async () => {
    const user = userEvent.setup();
    renderAt("/creator/tracks/t1");

    await user.selectOptions(await genreField(), "House");
    const sub = screen.getByLabelText("Sub-genre") as HTMLSelectElement;
    expect(optionTexts(sub)).toEqual(["No sub-genre", "Deep House", "Tech House"]); // "Old House" is switched off

    await user.selectOptions(screen.getByLabelText("Genre"), "Ambient / Experimental");
    expect(screen.queryByLabelText("Sub-genre")).not.toBeInTheDocument();
  });

  it("saves the title with the genre and the sub-genre, and says so", async () => {
    const user = userEvent.setup();
    renderAt("/creator/tracks/t1");

    await user.selectOptions(await genreField(), "House");
    await user.selectOptions(screen.getByLabelText("Sub-genre"), "Deep House");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    await waitFor(() => expect(puts).toEqual([{ title: "Glass Rain", genreId: "g-house", subGenreId: "s-deep" }]));
    expect(await screen.findByText("Genre saved.")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText("Genre")).toHaveValue("g-house"));
    expect(screen.getByLabelText("Sub-genre")).toHaveValue("s-deep");
  });

  it("drops the sub-genre when the genre changes, and sends null for a genre without one", async () => {
    const user = userEvent.setup();
    current = track({ genreId: "g-house", subGenreId: "s-deep" });
    renderAt("/creator/tracks/t1");

    const genre = await genreField();
    expect(genre).toHaveValue("g-house");
    expect(screen.getByLabelText("Sub-genre")).toHaveValue("s-deep");
    await user.selectOptions(genre, "Techno");
    expect(screen.getByLabelText("Sub-genre")).toHaveValue("");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    await waitFor(() => expect(puts).toEqual([{ title: "Glass Rain", genreId: "g-techno", subGenreId: null }]));
  });

  it("explains why Save does nothing until something is chosen", async () => {
    const user = userEvent.setup();
    renderAt("/creator/tracks/t1");
    await genreField();

    const save = screen.getByRole("button", { name: "Save genre" });
    expect(save).toHaveAttribute("aria-disabled", "true");
    expect(save).toHaveAccessibleDescription("Choose a genre or a sub-genre first.");
    await user.click(save);
    expect(puts).toEqual([]);
  });

  it("keeps a genre and a sub-genre that were switched off, marked as no longer offered", async () => {
    current = track({ genreId: "g-house", subGenreId: "s-old" });
    renderAt("/creator/tracks/t1");

    expect(await genreField()).toHaveValue("g-house");
    const sub = screen.getByLabelText("Sub-genre") as HTMLSelectElement;
    expect(optionTexts(sub)).toEqual(["No sub-genre", "Deep House", "Old House (no longer offered)", "Tech House"]);
    expect(sub).toHaveValue("s-old");
    cleanup();

    current = track({ genreId: "g-retired" });
    renderAt("/creator/tracks/t1");
    const genre = await genreField();
    expect(optionTexts(genre)).toEqual(["Choose a genre", "Ambient / Experimental", "House", "Retired (no longer offered)", "Techno"]);
    expect(genre).toHaveValue("g-retired");
  });

  it("shows the server's refusal", async () => {
    const user = userEvent.setup();
    server.use(http.put(`${API}/creator/tracks/:id`, () =>
      HttpResponse.json({ status: 422, message: "That genre is no longer offered. Choose another one." }, { status: 422 })));
    renderAt("/creator/tracks/t1");

    await user.selectOptions(await genreField(), "Techno");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("That genre is no longer offered. Choose another one.");
    expect(screen.queryByText("Genre saved.")).not.toBeInTheDocument();
  });

  it("says loading, then offers a retry when the list can't be loaded, and says when there are no genres", async () => {
    const user = userEvent.setup();
    let fail = true;
    let releaseError!: () => void;
    const errorGate = new Promise<void>((resolve) => { releaseError = resolve; });
    server.use(http.get(`${API}/catalog/genres`, async () => {
      if (!fail) return HttpResponse.json(GENRES);
      await errorGate;
      return new HttpResponse(null, { status: 500 });
    }));
    renderAt("/creator/tracks/t1");

    expect(await screen.findByText("Loading genres…")).toBeInTheDocument();
    releaseError();
    expect(await screen.findByText("The genres could not be loaded.")).toBeInTheDocument();
    fail = false;
    const alert = screen.getByText("The genres could not be loaded.").closest("[role='alert']") as HTMLElement;
    await user.click(within(alert).getByRole("button", { name: "Try again" }));
    expect(await genreField()).toBeInTheDocument();
    cleanup();

    server.use(http.get(`${API}/catalog/genres`, () => HttpResponse.json({ items: [GENRES.items[2]] }))); // only a switched-off one
    renderAt("/creator/tracks/t1");
    expect(await screen.findByText("No genres yet: ask an admin.")).toBeInTheDocument();
    expect(screen.queryByLabelText("Genre")).not.toBeInTheDocument();
  });
});

describe("Publish needs a genre", () => {
  it("is blocked with the reason while the track has no genre", async () => {
    const user = userEvent.setup();
    let publishCalls = 0;
    server.use(http.post(`${API}/creator/tracks/:id/publish`, () => { publishCalls += 1; return HttpResponse.json(current); }));
    renderAt("/creator/tracks/t1");
    await genreField();

    const publish = screen.getByRole("button", { name: "Publish track" });
    expect(publish).toHaveAttribute("aria-disabled", "true");
    expect(publish).toHaveAccessibleDescription("Choose a genre to publish.");
    expect(screen.getAllByText("Choose a genre to publish.").length).toBeGreaterThan(1); // the visible line and the button's reason
    await user.click(publish);
    expect(publishCalls).toBe(0);
  });

  it("is offered once the track has a genre", async () => {
    const user = userEvent.setup();
    let publishCalls = 0;
    server.use(http.post(`${API}/creator/tracks/:id/publish`, () => { publishCalls += 1; return HttpResponse.json(current); }));
    current = track({ genreId: "g-house" });
    renderAt("/creator/tracks/t1");
    await genreField();

    const publish = screen.getByRole("button", { name: "Publish track" });
    expect(publish).not.toHaveAttribute("aria-disabled", "true");
    expect(publish).toBeEnabled();
    expect(screen.queryByText("Choose a genre to publish.")).not.toBeInTheDocument();
    await user.click(publish);
    await waitFor(() => expect(publishCalls).toBe(1));
  });
});

describe("Track details once the track has been published (GS7b)", () => {
  it("shows a filled genre and sub-genre read-only, with the contact sentence and no Save", async () => {
    current = published({ genreId: "g-house", subGenreId: "s-deep" });
    renderAt("/creator/tracks/t1");

    const genre = await genreField();
    expect(genre).toBeDisabled();
    expect(genre).toHaveValue("g-house");
    const sub = screen.getByLabelText("Sub-genre");
    expect(sub).toBeDisabled();
    expect(sub).toHaveValue("s-deep");
    expect(genre).toHaveAccessibleDescription(expect.stringContaining("Contact us to change the genre of a published track."));
    expect(screen.getByRole("link", { name: "Contact us" })).toHaveAttribute("href", "/contact");
    expect(screen.queryByRole("button", { name: "Save genre" })).not.toBeInTheDocument();
  });

  it("lets the creator fill an empty sub-genre while the genre stays as it is", async () => {
    const user = userEvent.setup();
    current = published({ genreId: "g-house" });
    renderAt("/creator/tracks/t1");

    expect(await genreField()).toBeDisabled();
    const sub = screen.getByLabelText("Sub-genre");
    expect(sub).toBeEnabled();
    expect(screen.getByText(/once you save a genre or a sub-genre here, changing it means contacting us/)).toBeInTheDocument();
    await user.selectOptions(sub, "Tech House");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    await waitFor(() => expect(puts).toEqual([{ title: "Glass Rain", genreId: "g-house", subGenreId: "s-tech" }]));
    await waitFor(() => expect(screen.getByLabelText("Sub-genre")).toBeDisabled());
    expect(screen.queryByRole("button", { name: "Save genre" })).not.toBeInTheDocument();
  });

  it("reminds that a published track has no genre, and lets the creator choose one", async () => {
    const user = userEvent.setup();
    current = published();
    renderAt("/creator/tracks/t1");

    const genre = await genreField();
    expect(genre).toBeEnabled();
    expect(screen.getByText("This track has no genre yet. Choose one so listeners can find it by genre.")).toBeInTheDocument();
    // An already published track isn't told to choose a genre "to publish".
    expect(screen.queryByText("Choose a genre to publish.")).not.toBeInTheDocument();
    await user.selectOptions(genre, "Techno");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    await waitFor(() => expect(puts).toEqual([{ title: "Glass Rain", genreId: "g-techno", subGenreId: null }]));
    await waitFor(() => expect(screen.getByLabelText("Genre")).toBeDisabled());
    expect(screen.queryByText("This track has no genre yet. Choose one so listeners can find it by genre.")).not.toBeInTheDocument();
  });

  it("has nothing left to change for a genre without sub-genres", async () => {
    current = published({ genreId: "g-ambient" });
    renderAt("/creator/tracks/t1");

    expect(await genreField()).toBeDisabled();
    expect(screen.queryByLabelText("Sub-genre")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Save genre" })).not.toBeInTheDocument();
  });

  it("lets an admin change a published track's genre", async () => {
    const user = userEvent.setup();
    current = published({ genreId: "g-house", subGenreId: "s-deep" });
    renderAt("/creator/tracks/t1", "admin");

    const genre = await genreField();
    expect(genre).toBeEnabled();
    expect(screen.getByLabelText("Sub-genre")).toBeEnabled();
    expect(screen.queryByText(/to change the genre of a published track/)).not.toBeInTheDocument();
    await user.selectOptions(genre, "Techno");
    await user.selectOptions(screen.getByLabelText("Sub-genre"), "Hard Techno");
    await user.click(screen.getByRole("button", { name: "Save genre" }));

    await waitFor(() => expect(puts).toEqual([{ title: "Glass Rain", genreId: "g-techno", subGenreId: "s-hard" }]));
  });

  it("is read-only, with no Save, for a track taken down by moderation", async () => {
    current = track({ genreId: "g-house", lockedByModeration: true });
    renderAt("/creator/tracks/t1");

    const genre = await genreField();
    expect(genre).toBeDisabled();
    expect(genre).toHaveAccessibleDescription(expect.stringContaining("taken down by moderation"));
    expect(screen.getByLabelText("Sub-genre")).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Save genre" })).not.toBeInTheDocument();
  });
});

describe("My Tracks: the reminder for published tracks with no genre (GS8)", () => {
  const RELEASE = { id: "r1", title: "Glass Rain EP", slug: "glass-rain-ep", status: "Published", publishedAt: NOW, createdAt: NOW, updatedAt: NOW, coverUrl: null, deleteBlockedReason: null };

  it("links a published track without a genre to its genre field, and no other track", async () => {
    server.use(http.get(`${API}/creator/releases`, () => HttpResponse.json({
      items: [{
        release: RELEASE,
        tracks: [
          published({ id: "t1", title: "No Genre Yet" }),
          published({ id: "t2", title: "Has A Genre", genreId: "g-house" }),
          track({ id: "t3", title: "Still A Draft" }),
        ],
      }],
      totalCount: 1, page: 1, pageSize: 20,
    })));
    renderAt("/creator/tracks");

    const reminder = await screen.findByRole("link", { name: "Choose a genre for No Genre Yet" });
    expect(reminder).toHaveAttribute("href", "/creator/tracks/t1#track-genre");
    expect(reminder).toHaveTextContent("Choose a genre");
    expect(reminder.className).toMatch(/min-h-11/);
    expect(screen.queryByRole("link", { name: "Choose a genre for Has A Genre" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Choose a genre for Still A Draft" })).not.toBeInTheDocument();
  });

  it("lands on the genre field with the keyboard on it", async () => {
    current = published();
    renderAt("/creator/tracks/t1#track-genre");

    const genre = await genreField();
    await waitFor(() => expect(genre).toHaveFocus());
  });

  it("asks for the genre list once for the page", async () => {
    renderAt("/creator/tracks/t1");
    await genreField();
    expect(genreCalls).toBe(1);
  });
});

// D68 (PD191): publishing also needs a confirmed email.
describe("Publish, for a creator whose email isn't confirmed", () => {
  it("can be focused and says why it doesn't work, and nothing is sent", async () => {
    let publishes = 0;
    current = track({ genreId: "g-house" });
    server.use(
      http.get(`${API}/account/me`, () => HttpResponse.json({ email: "x@example.com", hasPassword: true, signInMethods: ["password"], emailConfirmed: false })),
      http.post(`${API}/creator/tracks/:id/publish`, () => { publishes += 1; return HttpResponse.json(current); }),
    );
    renderAt("/creator/tracks/t1");

    const button = await screen.findByRole("button", { name: "Publish track" });
    await waitFor(() => { expect(button).toHaveAccessibleDescription("Confirm your email to upload and publish."); });
    await userEvent.click(screen.getByRole("button", { name: "Publish track" }));
    expect(screen.getByRole("button", { name: "Publish track" })).toHaveFocus();
    expect(publishes).toBe(0);
  });
});
