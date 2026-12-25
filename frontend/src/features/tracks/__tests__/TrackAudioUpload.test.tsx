import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { TrackAudioUpload } from "@/features/tracks/components/TrackAudioUpload";
import { CreatorQuotaAdminPanel } from "@/features/tracks/components/CreatorQuotaAdminPanel";
import type { CreatorTrack } from "@/features/tracks/tracks.types";

const API = "http://localhost/api/v1";
const TRACK: CreatorTrack = {
  id: "t1", releaseId: "r1", title: "T", slug: "t", status: "Uploaded", genreId: null, publishedAt: null,
  createdAt: "2026-11-27T00:00:00Z", updatedAt: "2026-11-27T00:00:00Z",
};
const QUOTA = {
  tier: "New",
  uploadsPerDayResetsAt: null,
  items: [
    { key: "uploads_per_day", label: "Uploads today", used: 3, limit: 5, overridden: false },
    { key: "tracks_total", label: "Tracks", used: 1, limit: 50, overridden: false },
    { key: "storage_bytes_total", label: "Storage (bytes)", used: 0, limit: 5 * 1024 ** 3, overridden: false },
    { key: "pending_uploads", label: "Uploads waiting", used: 0, limit: 3, overridden: true },
  ],
};

let completeCalls = 0;
let overrideBodies: unknown[] = [];
const server = setupServer(
  http.get(`${API}/creator/upload-quota`, () => HttpResponse.json(QUOTA)),
  http.post(`${API}/creator/tracks/t1/original-upload`, () =>
    HttpResponse.json({ uploadUrl: "https://r2.test/put", signedContentType: "application/octet-stream", expiresAt: "", maxBytes: 1000, acceptedFormats: ["WAV"] })),
  http.post(`${API}/creator/tracks/t1/original-upload/complete`, () => {
    completeCalls += 1;
    return HttpResponse.json({ ...TRACK, originalBytes: 10, originalContentType: "audio/wav", inspectionPending: true });
  }),
  http.get(`${API}/platform/creators/a1/upload-quota`, () => HttpResponse.json(QUOTA)),
  http.put(`${API}/platform/creators/a1/upload-limit-override`, async ({ request }) => {
    overrideBodies.push(await request.json());
    return HttpResponse.json(QUOTA);
  }),
);

// The browser PUT to storage goes through XMLHttpRequest; jsdom's XHR is replaced with a controllable fake.
class FakeXhr {
  static mode: "ok" | "fail" | "hang" = "ok";
  upload: { onprogress: ((e: { lengthComputable: boolean; loaded: number; total: number }) => void) | null } = { onprogress: null };
  status = 0;
  onload: (() => void) | null = null;
  onerror: (() => void) | null = null;
  onabort: (() => void) | null = null;
  open() {}
  setRequestHeader() {}
  abort() { this.onabort?.(); }
  send() {
    if (FakeXhr.mode === "hang") { this.upload.onprogress?.({ lengthComputable: true, loaded: 5, total: 10 }); return; }
    setTimeout(() => {
      this.upload.onprogress?.({ lengthComputable: true, loaded: 10, total: 10 });
      if (FakeXhr.mode === "ok") { this.status = 200; this.onload?.(); } else this.onerror?.();
    }, 0);
  }
}

beforeAll(() => { server.listen({ onUnhandledFrame: "error" }); vi.stubGlobal("XMLHttpRequest", FakeXhr); });
afterEach(() => { server.resetHandlers(); cleanup(); completeCalls = 0; overrideBodies = []; FakeXhr.mode = "ok"; });
afterAll(() => { server.close(); vi.unstubAllGlobals(); });

function renderWithStore(ui: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><MemoryRouter>{ui}</MemoryRouter></Provider>);
}

const wav = () => new File([new Uint8Array(10)], "song.wav", { type: "audio/wav" });

describe("TrackAudioUpload", () => {
  it("shows the quota in plain words", async () => {
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    expect(await screen.findByText("3 of 5 uploads today")).toBeInTheDocument();
    expect(screen.getByText(/0 of 3 uploads being processed/)).toBeInTheDocument();
  });

  // D68 (PD191): a button that can be focused and says why, instead of a file input that can't.
  it("says to confirm the email first, on an Upload audio button that stays focusable", async () => {
    renderWithStore(<TrackAudioUpload track={TRACK} emailUnconfirmed />);
    const upload = screen.getByRole("button", { name: "Upload audio" });
    expect(upload).toHaveAccessibleDescription("Confirm your email to upload and publish.");
    upload.focus();
    expect(upload).toHaveFocus();
    expect(screen.queryByLabelText("Choose an audio file")).not.toBeInTheDocument();
  });

  it("gives a suspended creator the suspension as the reason, whatever their email", () => {
    renderWithStore(<TrackAudioUpload track={TRACK} emailUnconfirmed suspended />);
    expect(screen.getByLabelText("Choose an audio file")).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Upload audio" })).not.toBeInTheDocument();
  });

  it("shows an error state when the quota can't load", async () => {
    server.use(http.get(`${API}/creator/upload-quota`, () => new HttpResponse(null, { status: 500 })));
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    expect(await screen.findByText(/limits could not be loaded/i)).toBeInTheDocument();
  });

  it("uploads, completes and announces it", async () => {
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), wav());
    await waitFor(() => expect(completeCalls).toBe(1));
    expect(await screen.findByText("Audio uploaded. It is being checked.")).toBeInTheDocument();
  });

  it("shows the server's refusal when the quota is used up", async () => {
    server.use(http.post(`${API}/creator/tracks/t1/original-upload`, () =>
      HttpResponse.json({ status: 429, message: "You've started 5 of your 5 uploads for today." }, { status: 429 })));
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), wav());
    expect(await screen.findByRole("alert")).toHaveTextContent("5 of your 5 uploads");
  });

  it("refuses a file over the size cap before sending it", async () => {
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), new File([new Uint8Array(2000)], "big.wav", { type: "audio/wav" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/most allowed/);
    expect(completeCalls).toBe(0);
  });

  it("refuses a file over the known size cap without starting an upload", async () => {
    let starts = 0;
    server.use(
      http.get(`${API}/creator/upload-quota`, () => HttpResponse.json({ ...QUOTA, maxFileBytes: 1000 })),
      http.post(`${API}/creator/tracks/t1/original-upload`, () => {
        starts += 1;
        return HttpResponse.json({ uploadUrl: "https://r2.test/put", signedContentType: "application/octet-stream", expiresAt: "", maxBytes: 1000, acceptedFormats: ["WAV"] });
      }),
    );
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    expect(await screen.findByText("3 of 5 uploads today")).toBeInTheDocument();
    await user.upload(screen.getByLabelText(/choose an audio file/i), new File([new Uint8Array(2000)], "big.wav", { type: "audio/wav" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/didn't use one of today's uploads/);
    expect(starts).toBe(0);
  });

  it("shows the server's message when the file is refused (wrong type)", async () => {
    server.use(http.post(`${API}/creator/tracks/t1/original-upload/complete`, () =>
      HttpResponse.json({ status: 422, message: "That file isn't a WAV, FLAC, AIFF or MP3 audio file, so it was not accepted." }, { status: 422 })));
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), wav());
    expect(await screen.findByRole("alert")).toHaveTextContent(/isn't a WAV/);
  });

  it("can be cancelled mid-upload, and nothing is completed", async () => {
    FakeXhr.mode = "hang";
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), wav());
    await user.click(await screen.findByRole("button", { name: /cancel upload/i }));
    expect(await screen.findByText("Upload cancelled.")).toBeInTheDocument();
    expect(completeCalls).toBe(0);
  });

  it("says a failed transfer plainly", async () => {
    FakeXhr.mode = "fail";
    const user = userEvent.setup();
    renderWithStore(<TrackAudioUpload track={TRACK} />);
    await user.upload(screen.getByLabelText(/choose an audio file/i), wav());
    expect(await screen.findByRole("alert")).toHaveTextContent(/didn't finish uploading/);
  });

  it("shows why a track failed (identical file)", async () => {
    renderWithStore(<TrackAudioUpload track={{ ...TRACK, status: "Failed", failureReason: "This file is identical to your track \"First Light\"." }} />);
    expect(screen.getByRole("alert")).toHaveTextContent("First Light");
  });
});

describe("CreatorQuotaAdminPanel", () => {
  it("asks before saving an override; cancel sends nothing", async () => {
    const user = userEvent.setup();
    renderWithStore(<CreatorQuotaAdminPanel artistId="a1" />);
    await user.type(await screen.findByLabelText(/override value/i), "12");
    await user.click(screen.getByRole("button", { name: /save override/i }));
    await user.click(await screen.findByRole("button", { name: /^cancel$/i }));
    expect(overrideBodies).toHaveLength(0);

    await user.click(screen.getByRole("button", { name: /save override/i }));
    await user.click(await screen.findByRole("button", { name: /^change$/i }));
    await waitFor(() => expect(overrideBodies).toEqual([{ limitKey: "uploads_per_day", value: 12 }]));
  });
});
