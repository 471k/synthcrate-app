import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "../tracksApi";
import { ReleaseDeleteButton, TrackDeleteSection } from "../components/CatalogDeleteControls";
import type { CreatorRelease, CreatorTrack } from "../tracks.types";

// D19 P4: the creator's delete controls (track danger zone, release card button) and their confirmations.
const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

const API = "http://localhost/api/v1";
const NOW = "2026-12-01T10:00:00Z";
const TRACK: CreatorTrack = {
  id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Processed", genreId: null, publishedAt: null,
  createdAt: NOW, updatedAt: NOW, originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false,
  publishBlockedReason: null, deleteBlockedReason: null,
};
const RELEASE: CreatorRelease = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, coverUrl: null };

let deleted: string[] = [];
let deleteStatus = 204;
const server = setupServer(
  http.delete(`${API}/creator/:kind/:id`, ({ params }) => {
    if (deleteStatus !== 204) return HttpResponse.json({ message: "Your creator account is suspended, so you can't create, edit or upload anything right now." }, { status: deleteStatus });
    deleted.push(`${String(params.kind)}/${String(params.id)}`);
    return new HttpResponse(null, { status: 204 });
  }),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); vi.clearAllMocks(); deleted = []; deleteStatus = 204; });
afterAll(() => server.close());

function renderAt(element: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={["/creator/tracks/t1"]}>
        <Routes>
          <Route path="/creator/tracks/:id" element={element} />
          <Route path="/creator/tracks" element={<h1>My tracks</h1>} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe("TrackDeleteSection", () => {
  it("uses the draft wording, and Cancel deletes nothing", async () => {
    const user = userEvent.setup();
    renderAt(<TrackDeleteSection track={TRACK} />);

    await user.click(screen.getByRole("button", { name: "Delete track" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("Delete this track?");
    expect(dialog).toHaveTextContent("It will be removed from your catalog. This can't be undone.");
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

    await waitFor(() => expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument());
    expect(deleted).toEqual([]);
  });

  it("uses the published wording, deletes on confirm, toasts and goes back to My Tracks", async () => {
    const user = userEvent.setup();
    renderAt(<TrackDeleteSection track={{ ...TRACK, status: "Published", publishedAt: NOW }} />);

    await user.click(screen.getByRole("button", { name: "Delete track" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("It will disappear from its public page, your profile, charts and search results. Its plays stay in SynthCrate's records.");
    await user.click(within(dialog).getByRole("button", { name: "Delete track" }));

    expect(await screen.findByRole("heading", { name: "My tracks" })).toBeInTheDocument();
    expect(deleted).toEqual(["tracks/t1"]);
    expect(toastMock.success).toHaveBeenCalledWith("Track deleted.");
  });

  it("shows the reason instead of the button when moderation blocks it", () => {
    renderAt(<TrackDeleteSection track={{ ...TRACK, deleteBlockedReason: "This track is under review or was removed by moderation, so it can't be deleted right now." }} />);
    expect(screen.queryByRole("button", { name: "Delete track" })).not.toBeInTheDocument();
    expect(screen.getByText(/under review or was removed by moderation/)).toBeInTheDocument();
  });

  it("shows the server's refusal and stays on the page", async () => {
    deleteStatus = 403;
    const user = userEvent.setup();
    renderAt(<TrackDeleteSection track={TRACK} />);

    await user.click(screen.getByRole("button", { name: "Delete track" }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Delete track" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Your creator account is suspended");
    expect(screen.queryByRole("heading", { name: "My tracks" })).not.toBeInTheDocument();
  });
});

describe("ReleaseDeleteButton", () => {
  it("states the number of tracks, uses the published wording when any track is published, and deletes on confirm", async () => {
    const user = userEvent.setup();
    const tracks = [TRACK, { ...TRACK, id: "t2", status: "Published" as const }, { ...TRACK, id: "t3" }];
    renderAt(<ReleaseDeleteButton release={RELEASE} tracks={tracks} />);

    await user.click(screen.getByRole("button", { name: "Delete release Night Drive EP" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("This deletes the release and its 3 tracks.");
    expect(dialog).toHaveTextContent("They will disappear from their public pages");
    await user.click(within(dialog).getByRole("button", { name: "Delete release" }));

    await waitFor(() => expect(deleted).toEqual(["releases/r1"]));
    expect(toastMock.success).toHaveBeenCalledWith("Release deleted.");
  });

  it("uses the short wording for a draft release with one track", async () => {
    const user = userEvent.setup();
    renderAt(<ReleaseDeleteButton release={RELEASE} tracks={[TRACK]} />);

    await user.click(screen.getByRole("button", { name: "Delete release Night Drive EP" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("This deletes the release and its 1 track. This can't be undone.");
    expect(dialog).not.toHaveTextContent("public pages");
  });

  it("shows the reason instead of the button when moderation blocks it", () => {
    renderAt(<ReleaseDeleteButton release={{ ...RELEASE, deleteBlockedReason: "This release or one of its tracks is under review or was removed by moderation, so it can't be deleted right now." }} tracks={[TRACK]} />);
    expect(screen.queryByRole("button", { name: /Delete release/ })).not.toBeInTheDocument();
    expect(screen.getByText(/under review or was removed by moderation/)).toBeInTheDocument();
  });
});
