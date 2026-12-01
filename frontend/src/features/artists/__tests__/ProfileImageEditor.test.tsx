import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { artistsApi, type ProfileImageKind } from "../artistsApi";
import { ProfileImageEditor } from "../components/ProfileImageEditor";

// D16 P4. jsdom has no canvas, so the browser-side preparation is mocked; the storage PUT is mocked too (it is a
// presigned URL outside the API). The API calls go through MSW.
const prepareMock = vi.hoisted(() => vi.fn());
vi.mock("../prepareProfileImage", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../prepareProfileImage")>();
  return { ...actual, prepareProfileImage: prepareMock };
});
const putMock = vi.hoisted(() => vi.fn());
vi.mock("@/shared/utils/putWithProgress", () => ({ putWithProgress: putMock }));
const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

let completeStatus = 200;
let completeMessage = "";
let started: { kind: string; contentType: string } | null = null;
let completedWith: { kind: string; uploadId: string } | null = null;
let removed: string | null = null;
const UPLOAD_ID = "0123456789abcdef0123456789abcdef.jpg";

const server = setupServer(
  http.post("http://localhost/api/v1/artists/a1/images/:kind/upload", async ({ params, request }) => {
    started = { kind: String(params.kind), ...(await request.json() as { contentType: string }) };
    return HttpResponse.json({
      uploadUrl: "https://storage.test/signed", uploadId: UPLOAD_ID, contentType: "image/jpeg",
      expiresAt: "2026-12-01T10:15:00Z", maxBytes: 5 * 1024 * 1024,
    });
  }),
  http.post("http://localhost/api/v1/artists/a1/images/:kind/complete", async ({ params, request }) => {
    completedWith = { kind: String(params.kind), ...(await request.json() as { uploadId: string }) };
    return completeStatus === 200
      ? HttpResponse.json({ id: "a1" })
      : HttpResponse.json({ message: completeMessage }, { status: completeStatus });
  }),
  http.delete("http://localhost/api/v1/artists/a1/images/:kind", ({ params }) => {
    removed = String(params.kind);
    return HttpResponse.json({ id: "a1" });
  }),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => {
  server.resetHandlers(); cleanup(); vi.clearAllMocks();
  completeStatus = 200; completeMessage = ""; started = null; completedWith = null; removed = null;
});
afterAll(() => server.close());

function renderEditor(kind: ProfileImageKind, imageUrl: string | null = null) {
  const store = configureStore({
    reducer: { auth: authReducer, [artistsApi.reducerPath]: artistsApi.reducer },
    middleware: (gd) => gd().concat(artistsApi.middleware),
  });
  return render(
    <Provider store={store}>
      <ProfileImageEditor artistId="a1" kind={kind} imageUrl={imageUrl} />
    </Provider>,
  );
}

function pickFile(user: ReturnType<typeof userEvent.setup>, kind: ProfileImageKind) {
  const input = document.getElementById(`profile-image-${kind}`) as HTMLInputElement;
  return user.upload(input, new File([new Uint8Array([1, 2, 3])], "me.png", { type: "image/png" }));
}

describe("ProfileImageEditor", () => {
  it("shows the empty state for each kind", () => {
    renderEditor("photo");
    expect(screen.getByText("No photo yet")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Upload photo" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Remove" })).not.toBeInTheDocument();
    cleanup();
    renderEditor("header");
    expect(screen.getByText("No header image yet")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Upload header" })).toBeInTheDocument();
  });

  it("shows the current image with a Remove button", () => {
    renderEditor("header", "https://cdn.test/h.jpg");
    expect(screen.getByRole("img", { name: "Your header image" })).toHaveAttribute("src", "https://cdn.test/h.jpg");
    expect(screen.getByRole("button", { name: "Remove" })).toBeInTheDocument();
  });

  it.each<ProfileImageKind>(["photo", "header"])("uploads a %s: prepare, start as JPEG, PUT the prepared file, complete", async (kind) => {
    const prepared = new Blob([new Uint8Array([0xff, 0xd8, 0xff])], { type: "image/jpeg" });
    prepareMock.mockResolvedValue(prepared);
    putMock.mockResolvedValue(true);
    const user = userEvent.setup();
    renderEditor(kind);

    await pickFile(user, kind);

    await waitFor(() => expect(completedWith).toEqual({ kind, uploadId: UPLOAD_ID }));
    expect(prepareMock).toHaveBeenCalledWith(expect.any(File), kind);
    expect(started).toEqual({ kind, contentType: "image/jpeg" });
    expect(putMock).toHaveBeenCalledWith("https://storage.test/signed", prepared, "image/jpeg", expect.any(Function), expect.any(AbortSignal));
    const saved = kind === "photo" ? "Profile photo updated." : "Header image updated.";
    await waitFor(() => expect(toastMock.success).toHaveBeenCalledWith(saved));
  });

  it("shows a progress bar while the file uploads", async () => {
    prepareMock.mockResolvedValue(new Blob([new Uint8Array([1])], { type: "image/jpeg" }));
    let finishPut: (sent: boolean) => void = () => {};
    putMock.mockImplementation((_url: string, _body: Blob, _type: string, onProgress: (pct: number) => void) => {
      onProgress(40);
      return new Promise<boolean>((resolve) => { finishPut = resolve; });
    });
    const user = userEvent.setup();
    renderEditor("photo");

    await pickFile(user, "photo");

    const bar = await screen.findByRole("progressbar", { name: "Profile photo upload progress" });
    expect(bar).toHaveAttribute("aria-valuenow", "40");
    expect(screen.getByRole("button", { name: "Upload photo" })).toBeDisabled();
    finishPut(true);
    await waitFor(() => expect(screen.queryByRole("progressbar")).not.toBeInTheDocument());
  });

  it("shows the server's refusal message", async () => {
    prepareMock.mockResolvedValue(new Blob([new Uint8Array([1])], { type: "image/jpeg" }));
    putMock.mockResolvedValue(true);
    completeStatus = 422;
    completeMessage = "Only JPEG, PNG or WebP images can be used.";
    const user = userEvent.setup();
    renderEditor("photo");

    await pickFile(user, "photo");

    expect(await screen.findByRole("alert")).toHaveTextContent("Only JPEG, PNG or WebP images can be used.");
    expect(toastMock.success).not.toHaveBeenCalled();
  });

  it("shows a generic message when the storage upload fails", async () => {
    prepareMock.mockResolvedValue(new Blob([new Uint8Array([1])], { type: "image/jpeg" }));
    putMock.mockRejectedValue(new Error("upload failed"));
    const user = userEvent.setup();
    renderEditor("photo");

    await pickFile(user, "photo");

    expect(await screen.findByRole("alert")).toHaveTextContent("Upload failed. Try again.");
    expect(completedWith).toBeNull();
  });

  it("shows the preparation refusal and never starts an upload", async () => {
    const { ProfileImageRejected } = await import("../prepareProfileImage");
    prepareMock.mockRejectedValue(new ProfileImageRejected("That image is larger than 20 MB. Choose a smaller one."));
    const user = userEvent.setup();
    renderEditor("photo");

    await pickFile(user, "photo");

    expect(await screen.findByRole("alert")).toHaveTextContent("That image is larger than 20 MB. Choose a smaller one.");
    expect(started).toBeNull();
  });

  it("asks before removing, and Keep it leaves the image", async () => {
    const user = userEvent.setup();
    renderEditor("photo", "https://cdn.test/p.jpg");

    await user.click(screen.getByRole("button", { name: "Remove" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("Remove your profile photo?");
    expect(dialog).toHaveTextContent("Your public page will show your initials instead.");
    await user.click(screen.getByRole("button", { name: "Keep it" }));

    await waitFor(() => expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument());
    expect(removed).toBeNull();
  });

  it("removes after confirmation", async () => {
    const user = userEvent.setup();
    renderEditor("header", "https://cdn.test/h.jpg");

    await user.click(screen.getByRole("button", { name: "Remove" }));
    await screen.findByRole("alertdialog");
    await user.click(screen.getAllByRole("button", { name: "Remove" }).at(-1)!);

    await waitFor(() => expect(removed).toBe("header"));
    await waitFor(() => expect(toastMock.success).toHaveBeenCalledWith("Header image removed."));
  });
});
