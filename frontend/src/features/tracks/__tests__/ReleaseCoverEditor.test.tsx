import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "../tracksApi";
import { ReleaseCoverEditor } from "../components/ReleaseCoverEditor";

// D18 P5. jsdom has no canvas, so the preparation is mocked, as is the storage PUT (a presigned URL outside the API) and
// the crop dialog (a stand-in returning a fixed area; the real one is tested in shared/components/__tests__).
const prepareMock = vi.hoisted(() => vi.fn());
vi.mock("@/shared/utils/prepareImage", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/shared/utils/prepareImage")>();
  return { ...actual, prepareImage: prepareMock };
});
const cropProps = vi.hoisted(() => ({ last: null as null | { aspect: number; title: string; minSourcePx?: number } }));
vi.mock("@/shared/components/ImageCropDialog", () => ({
  default: (props: { aspect: number; title: string; minSourcePx?: number; onConfirm: (a: { x: number; y: number; width: number; height: number }) => void; onCancel: () => void }) => {
    cropProps.last = { aspect: props.aspect, title: props.title, minSourcePx: props.minSourcePx };
    return (
      <div role="dialog" aria-label={props.title}>
        <button type="button" onClick={() => props.onConfirm({ x: 0, y: 0, width: 2000, height: 2000 })}>Use this crop</button>
        <button type="button" onClick={props.onCancel}>Cancel</button>
      </div>
    );
  },
}));
const putMock = vi.hoisted(() => vi.fn());
vi.mock("@/shared/utils/putWithProgress", () => ({ putWithProgress: putMock }));
const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

const API = "http://localhost/api/v1";
const UPLOAD_ID = "0123456789abcdef0123456789abcdef.jpg";
let startedWith: unknown = null;
let completedWith: unknown = null;
let completeStatus = 200;
let removed = false;

const server = setupServer(
  http.post(`${API}/creator/releases/r1/cover/upload`, async ({ request }) => {
    startedWith = await request.json();
    return HttpResponse.json({ uploadUrl: "https://storage.test/signed", uploadId: UPLOAD_ID, contentType: "image/jpeg", expiresAt: "2026-12-01T10:15:00Z", maxBytes: 10 * 1024 * 1024 });
  }),
  http.post(`${API}/creator/releases/r1/cover/complete`, async ({ request }) => {
    completedWith = await request.json();
    return completeStatus === 200
      ? HttpResponse.json({ id: "r1" })
      : HttpResponse.json({ message: "This image contains camera or location data. Upload it through SynthCrate's upload button, which removes that data." }, { status: completeStatus });
  }),
  http.delete(`${API}/creator/releases/r1/cover`, () => { removed = true; return HttpResponse.json({ id: "r1" }); }),
  http.get(`${API}/creator/releases`, () => HttpResponse.json({ items: [], totalCount: 0, page: 1, pageSize: 20 })),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => {
  server.resetHandlers(); cleanup(); vi.clearAllMocks();
  startedWith = null; completedWith = null; completeStatus = 200; removed = false; cropProps.last = null;
});
afterAll(() => server.close());

function renderEditor(coverUrl: string | null = null) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><ReleaseCoverEditor releaseId="r1" releaseTitle="Night Drive EP" coverUrl={coverUrl} /></Provider>);
}

async function pickAndCrop(user: ReturnType<typeof userEvent.setup>) {
  const input = document.getElementById("release-cover-r1") as HTMLInputElement;
  await user.upload(input, new File([new Uint8Array([1, 2, 3])], "art.png", { type: "image/png" }));
  await user.click(await screen.findByRole("button", { name: "Use this crop" }));
}

describe("ReleaseCoverEditor", () => {
  it("shows the empty state, and the current cover with Remove when there is one", () => {
    renderEditor();
    expect(screen.getByText("No cover yet")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Upload cover for Night Drive EP" })).toHaveTextContent("Upload cover");
    expect(screen.queryByRole("button", { name: /Remove/ })).not.toBeInTheDocument();
    cleanup();

    renderEditor("https://cdn.test/c.jpg");
    expect(screen.getByRole("img", { name: "Cover of Night Drive EP" })).toHaveAttribute("src", "https://cdn.test/c.jpg");
    expect(screen.getByRole("button", { name: "Remove cover of Night Drive EP" })).toBeInTheDocument();
    expect(screen.queryByText("No cover yet")).not.toBeInTheDocument();
  });

  it("uploads: square crop with the 640 px floor, prepare at most 3000×3000, start as JPEG, PUT, complete, toast", async () => {
    const prepared = new Blob([new Uint8Array([0xff, 0xd8, 0xff])], { type: "image/jpeg" });
    prepareMock.mockResolvedValue(prepared);
    putMock.mockResolvedValue(true);
    const user = userEvent.setup();
    renderEditor();

    await pickAndCrop(user);

    await waitFor(() => expect(completedWith).toEqual({ uploadId: UPLOAD_ID }));
    expect(cropProps.last).toEqual({ aspect: 1, title: "Frame the cover of Night Drive EP", minSourcePx: 640 });
    expect(prepareMock).toHaveBeenCalledWith(expect.any(File), expect.objectContaining({
      area: { x: 0, y: 0, width: 2000, height: 2000 }, output: { width: 3000, height: 3000 }, minSourcePx: 640,
    }));
    expect(startedWith).toEqual({ contentType: "image/jpeg" });
    expect(putMock).toHaveBeenCalledWith("https://storage.test/signed", prepared, "image/jpeg", expect.any(Function), expect.any(AbortSignal));
    await waitFor(() => expect(toastMock.success).toHaveBeenCalledWith("Cover updated."));
  });

  it("shows upload progress and disables the button meanwhile", async () => {
    prepareMock.mockResolvedValue(new Blob([new Uint8Array([1])], { type: "image/jpeg" }));
    let finishPut: (sent: boolean) => void = () => {};
    putMock.mockImplementation((_u: string, _b: Blob, _t: string, onProgress: (pct: number) => void) => {
      onProgress(55);
      return new Promise<boolean>((resolve) => { finishPut = resolve; });
    });
    const user = userEvent.setup();
    renderEditor();

    await pickAndCrop(user);

    const bar = await screen.findByRole("progressbar", { name: "Cover upload progress for Night Drive EP" });
    expect(bar).toHaveAttribute("aria-valuenow", "55");
    expect(screen.getByRole("button", { name: "Upload cover for Night Drive EP" })).toBeDisabled();
    finishPut(true);
    await waitFor(() => expect(screen.queryByRole("progressbar")).not.toBeInTheDocument());
  });

  it("shows the server's refusal, or the generic message when the storage upload fails", async () => {
    prepareMock.mockResolvedValue(new Blob([new Uint8Array([1])], { type: "image/jpeg" }));
    putMock.mockResolvedValue(true);
    completeStatus = 422;
    const user = userEvent.setup();
    renderEditor();
    await pickAndCrop(user);
    expect(await screen.findByRole("alert")).toHaveTextContent("This image contains camera or location data.");
    cleanup();

    putMock.mockRejectedValue(new Error("upload failed"));
    renderEditor();
    await pickAndCrop(user);
    expect(await screen.findByRole("alert")).toHaveTextContent("Upload failed. Try again.");
  });

  it("shows the too-small refusal from the preparation and never starts an upload", async () => {
    const { ImageRejected } = await import("@/shared/utils/prepareImage");
    prepareMock.mockRejectedValue(new ImageRejected("This image is too small for a cover. Use at least 640×640 pixels; 1400×1400 or more looks best."));
    const user = userEvent.setup();
    renderEditor();

    await pickAndCrop(user);

    expect(await screen.findByRole("alert")).toHaveTextContent("This image is too small for a cover.");
    expect(startedWith).toBeNull();
  });

  it("cancelling the crop uploads nothing", async () => {
    const user = userEvent.setup();
    renderEditor();
    const input = document.getElementById("release-cover-r1") as HTMLInputElement;
    await user.upload(input, new File([new Uint8Array([1])], "art.png", { type: "image/png" }));
    await user.click(await screen.findByRole("button", { name: "Cancel" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(prepareMock).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Upload cover for Night Drive EP" })).toBeEnabled();
  });

  it("asks before removing; Keep it leaves the cover, Remove deletes it", async () => {
    const user = userEvent.setup();
    renderEditor("https://cdn.test/c.jpg");

    await user.click(screen.getByRole("button", { name: "Remove cover of Night Drive EP" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("Remove this cover?");
    expect(dialog).toHaveTextContent("The release will show a placeholder.");
    await user.click(screen.getByRole("button", { name: "Keep it" }));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument());
    expect(removed).toBe(false);

    await user.click(screen.getByRole("button", { name: "Remove cover of Night Drive EP" }));
    await screen.findByRole("alertdialog");
    await user.click(screen.getByRole("button", { name: "Remove" }));
    await waitFor(() => expect(removed).toBe(true));
    await waitFor(() => expect(toastMock.success).toHaveBeenCalledWith("Cover removed."));
  });
});
