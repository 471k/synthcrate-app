import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import playerReducer, { type PlayerStatus } from "@/features/player/playerSlice";
import { previewApi } from "@/features/player/previewApi";
import { PlayerHost } from "@/features/player/components/PlayerHost";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

const API = "http://localhost/api/v1";
const row = (id: string, title: string, hasPreview = true): PublicCatalogTrack => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
  coverUrl: null, durationMs: 200000, publishedAt: null, genreName: null, genreSlug: null, vocalsMode: null, hasPreview,
});
const TRACKS = [row("t1", "Night Drive"), row("t2", "Glass Rain", false), row("t3", "Low Tide")];
const preview = (slug: string) => ({
  url: `https://acct.r2.cloudflarestorage.com/audio/audio/preview/${slug}.m4a?X-Amz-Signature=x`,
  expiresAt: new Date(Date.now() + 300_000).toISOString(), startMs: 40000, durationMs: 120000, trackDurationMs: 200000,
});

let requested: string[] = [];
const server = setupServer(
  http.get(`${API}/tracks/:slug/preview`, ({ params }) => {
    requested.push(String(params.slug));
    return HttpResponse.json(preview(String(params.slug)));
  }),
);

let play: ReturnType<typeof vi.fn>;
let pause: ReturnType<typeof vi.fn>;
let setActionHandler: ReturnType<typeof vi.fn>;
let session: { metadata: unknown; setActionHandler: typeof setActionHandler };

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
beforeEach(() => {
  play = vi.fn(() => Promise.resolve());
  pause = vi.fn();
  vi.spyOn(window.HTMLMediaElement.prototype, "play").mockImplementation(play as unknown as () => Promise<void>);
  vi.spyOn(window.HTMLMediaElement.prototype, "pause").mockImplementation(pause as unknown as () => void);
  vi.spyOn(window.HTMLMediaElement.prototype, "load").mockImplementation(() => {});
  setActionHandler = vi.fn();
  session = { metadata: null, setActionHandler };
  Object.defineProperty(navigator, "mediaSession", { value: session, configurable: true });
  vi.stubGlobal("MediaMetadata", class { init: unknown; constructor(init: unknown) { this.init = init; } });
});
afterEach(() => {
  server.resetHandlers();
  cleanup();
  requested = [];
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});
afterAll(() => server.close());

function makeStore() {
  return configureStore({
    reducer: { auth: authReducer, player: playerReducer, [previewApi.reducerPath]: previewApi.reducer },
    middleware: (gd) => gd().concat(previewApi.middleware),
  });
}

function renderList(store = makeStore(), tracks = TRACKS) {
  render(
    <Provider store={store}>
      <MemoryRouter>
        <TrackList label="Tracks" variant="table" tracks={tracks}>
          {tracks.map((t) => <TrackRow key={t.id} track={t} />)}
        </TrackList>
        <PlayerHost />
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

const statusOf = (store: ReturnType<typeof makeStore>): PlayerStatus => store.getState().player.status;
const audio = () => screen.getByTestId("player-audio") as HTMLAudioElement;

describe("row play control", () => {
  it("names the track and creator, says it is not pressed, and only tracks with a preview have one", () => {
    renderList();
    expect(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" })).toHaveAttribute("aria-pressed", "false");
    expect(screen.getByRole("button", { name: "Play Low Tide by Ana Kola" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Play Glass Rain/ })).not.toBeInTheDocument();
    expect(screen.getAllByTestId("play-button")).toHaveLength(2);
  });

  it("puts the listener tour's target on the first track with a preview", () => {
    renderList();
    expect(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" })).toHaveAttribute("data-tour", "listener-play-button");
    expect(screen.getByRole("button", { name: "Play Low Tide by Ana Kola" })).not.toHaveAttribute("data-tour");
  });

  it("never autoplays: nothing is fetched or played until a listener presses play", async () => {
    renderList();
    await new Promise((r) => setTimeout(r, 50));
    expect(requested).toEqual([]);
    expect(play).not.toHaveBeenCalled();
    expect(audio().getAttribute("src")).toBeNull();
    expect(screen.queryByTestId("player-bar")).not.toBeInTheDocument();
  });

  it("plays on press: one link for that track, the bar opens, the control becomes Pause, pressing again pauses", async () => {
    const user = userEvent.setup();
    const store = renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(audio().getAttribute("src")).toContain("/audio/preview/night-drive.m4a"));
    expect(requested).toEqual(["night-drive"]);
    expect(play).toHaveBeenCalled();
    act(() => { fireEvent.playing(audio()); });
    const pauseButtons = await screen.findAllByRole("button", { name: "Pause Night Drive" });
    expect(pauseButtons[0]).toHaveAttribute("aria-pressed", "true");
    expect(await screen.findByTestId("player-bar")).toBeInTheDocument();
    expect(screen.getByText("Preview: Night Drive by Ana Kola")).toBeInTheDocument();

    await user.click(pauseButtons[0]);
    expect(statusOf(store)).toBe("paused");
    await waitFor(() => expect(pause).toHaveBeenCalled());
  });

  it("the queue is the list: the end of a clip plays the next track with a preview, and the end of the list stops", async () => {
    const user = userEvent.setup();
    const store = renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(audio().getAttribute("src")).toContain("night-drive"));
    act(() => { fireEvent.playing(audio()); fireEvent.ended(audio()); });
    await waitFor(() => expect(audio().getAttribute("src")).toContain("low-tide"));
    expect(requested).toEqual(["night-drive", "low-tide"]);
    act(() => { fireEvent.playing(audio()); fireEvent.ended(audio()); });
    expect(statusOf(store)).toBe("paused");
    expect(requested).toHaveLength(2);
  });
});

describe("states", () => {
  it("a failed link shows the error with a retry that asks again", async () => {
    let calls = 0;
    server.use(http.get(`${API}/tracks/:slug/preview`, ({ params }) => {
      calls += 1;
      return calls === 1 ? HttpResponse.json({ message: "boom" }, { status: 500 }) : HttpResponse.json(preview(String(params.slug)));
    }));
    const user = userEvent.setup();
    renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    const bar = await screen.findByTestId("player-bar");
    expect(await within(bar).findByRole("alert")).toHaveTextContent("Couldn't load this preview.");
    await user.click(within(bar).getByRole("button", { name: "Try again" }));
    await waitFor(() => expect(audio().getAttribute("src")).toContain("night-drive"));
    expect(calls).toBe(2);
  });

  it("a track whose preview has gone (404) loses its control, silently", async () => {
    server.use(http.get(`${API}/tracks/:slug/preview`, () => HttpResponse.json({ status: 404, message: "Preview not found" }, { status: 404 })));
    const user = userEvent.setup();
    renderList(makeStore(), [row("t1", "Night Drive")]);
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(screen.queryByRole("button", { name: /^(Play|Pause) Night Drive/ })).not.toBeInTheDocument());
    expect(screen.queryByTestId("player-bar")).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("previews switched off (PREVIEWS_OFF): every control goes and nothing breaks", async () => {
    server.use(http.get(`${API}/tracks/:slug/preview`, () =>
      HttpResponse.json({ status: 404, message: "Preview not found", code: "PREVIEWS_OFF" }, { status: 404 })));
    const user = userEvent.setup();
    renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(screen.queryAllByTestId("play-button")).toHaveLength(0));
    expect(screen.getByRole("link", { name: "Low Tide" })).toBeInTheDocument();
  });

  it("an expired link is asked for again once and playback resumes where it was", async () => {
    let calls = 0;
    server.use(http.get(`${API}/tracks/:slug/preview`, ({ params }) => {
      calls += 1;
      return HttpResponse.json({ ...preview(`${String(params.slug)}-${calls}`), expiresAt: calls === 1 ? new Date(Date.now() - 1000).toISOString() : new Date(Date.now() + 300_000).toISOString() });
    }));
    const user = userEvent.setup();
    const store = renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(audio().getAttribute("src")).toContain("night-drive-1"));
    act(() => { fireEvent.playing(audio()); fireEvent.error(audio()); });
    await waitFor(() => expect(audio().getAttribute("src")).toContain("night-drive-2"));
    expect(statusOf(store)).toBe("loading");
    act(() => { fireEvent.error(audio()); });
    expect(statusOf(store)).toBe("error");
    expect(calls).toBe(2);
  });
});

describe("Media Session", () => {
  it("sets the track's metadata and handlers while playing, and clears them when the player closes", async () => {
    const user = userEvent.setup();
    renderList();
    await user.click(screen.getByRole("button", { name: "Play Night Drive by Ana Kola" }));
    await waitFor(() => expect(session.metadata).toEqual({ init: { title: "Night Drive", artist: "Ana Kola", artwork: [] } }));
    const actions = setActionHandler.mock.calls.map((c) => c[0]);
    expect(actions).toEqual(expect.arrayContaining(["play", "pause", "previoustrack", "nexttrack", "seekto"]));

    await user.click(await screen.findByRole("button", { name: "Close player" }));
    await waitFor(() => expect(session.metadata).toBeNull());
    expect(setActionHandler).toHaveBeenCalledWith("play", null);
    expect(screen.queryByTestId("player-bar")).not.toBeInTheDocument();
  });
});
