import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, renderHook } from "@testing-library/react";
import { useCroppedImageUpload, type CroppedImageUploadOptions } from "../useCroppedImageUpload";

// SF6 (D29): the shared crop-and-upload flow's states, without either editor around it.
const putMock = vi.hoisted(() => vi.fn());
vi.mock("@/shared/utils/putWithProgress", () => ({ putWithProgress: putMock }));
const toastMock = vi.hoisted(() => ({ success: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

const AREA = { x: 0, y: 0, width: 100, height: 100 };
const STARTED = { uploadUrl: "https://upload.test/put", uploadId: "u1", contentType: "image/jpeg", maxBytes: 1000 };
const png = (bytes = 10) => new File([new Uint8Array(bytes)], "a.png", { type: "image/png" });

function setup(overrides: Partial<CroppedImageUploadOptions> = {}) {
  const options: CroppedImageUploadOptions = {
    prepare: vi.fn(async () => new Blob([new Uint8Array(10)], { type: "image/jpeg" })),
    start: vi.fn(async () => ({ data: STARTED })),
    complete: vi.fn(async () => ({ data: null })),
    remove: vi.fn(async () => ({ data: null })),
    messages: { saved: "Saved.", removed: "Removed.", removeFailed: "Could not remove." },
    ...overrides,
  };
  const hook = renderHook(() => useCroppedImageUpload(options));
  return { options, hook };
}

beforeEach(() => {
  putMock.mockReset();
  putMock.mockImplementation(async (_url: string, _body: Blob, _type: string, onProgress: (p: number) => void) => {
    onProgress(100);
    return true;
  });
  toastMock.success.mockReset();
});

describe("useCroppedImageUpload", () => {
  it("refuses a file of the wrong type before the crop dialog opens", () => {
    const { hook } = setup();
    act(() => hook.result.current.onFile(new File(["x"], "a.gif", { type: "image/gif" })));
    expect(hook.result.current.cropFile).toBeNull();
    expect(hook.result.current.error).toMatch(/JPEG, PNG or WebP/i);
    expect(hook.result.current.phase).toBe("idle");
  });

  it("opens the crop dialog for a valid file, and cancelling it changes nothing else", () => {
    const { hook, options } = setup();
    const file = png();
    act(() => hook.result.current.onFile(file));
    expect(hook.result.current.cropFile).toBe(file);
    act(() => hook.result.current.onCropCancel());
    expect(hook.result.current.cropFile).toBeNull();
    expect(hook.result.current.phase).toBe("idle");
    expect(hook.result.current.error).toBeNull();
    expect(options.start).not.toHaveBeenCalled();
  });

  it("shows the server's message when the upload can't start", async () => {
    const { hook } = setup({ start: vi.fn(async () => ({ error: { status: 403, data: { message: "Your account is suspended." } } })) });
    act(() => hook.result.current.onFile(png()));
    await act(() => hook.result.current.onCropConfirm(AREA));
    expect(hook.result.current.error).toBe("Your account is suspended.");
    expect(hook.result.current.phase).toBe("idle");
    expect(putMock).not.toHaveBeenCalled();
  });

  it("refuses an image still over the server's cap after resizing", async () => {
    const { hook } = setup({ prepare: vi.fn(async () => new Blob([new Uint8Array(2000)])) });
    act(() => hook.result.current.onFile(png()));
    await act(() => hook.result.current.onCropConfirm(AREA));
    expect(hook.result.current.error).toBe("That image is still too large after resizing. Try a smaller one.");
    expect(putMock).not.toHaveBeenCalled();
  });

  it("says the upload failed when the PUT fails, and never completes", async () => {
    putMock.mockRejectedValueOnce(new Error("network"));
    const { hook, options } = setup();
    act(() => hook.result.current.onFile(png()));
    await act(() => hook.result.current.onCropConfirm(AREA));
    expect(hook.result.current.error).toBe("Upload failed. Try again.");
    expect(hook.result.current.phase).toBe("idle");
    expect(options.complete).not.toHaveBeenCalled();
  });

  it("announces a cancelled PUT without an error", async () => {
    putMock.mockResolvedValueOnce(false);
    const { hook, options } = setup();
    act(() => hook.result.current.onFile(png()));
    await act(() => hook.result.current.onCropConfirm(AREA));
    expect(hook.result.current.announcement).toBe("Upload cancelled.");
    expect(hook.result.current.error).toBeNull();
    expect(options.complete).not.toHaveBeenCalled();
  });

  it("uploads, completes with the upload id, announces and toasts", async () => {
    const { hook, options } = setup();
    act(() => hook.result.current.onFile(png()));
    await act(() => hook.result.current.onCropConfirm(AREA));
    expect(options.prepare).toHaveBeenCalledWith(expect.any(File), AREA);
    expect(putMock).toHaveBeenCalledWith(STARTED.uploadUrl, expect.any(Blob), "image/jpeg", expect.any(Function), expect.any(AbortSignal));
    expect(options.complete).toHaveBeenCalledWith("u1");
    expect(hook.result.current.phase).toBe("idle");
    expect(hook.result.current.progress).toBe(0);
    expect(hook.result.current.announcement).toBe("Saved.");
    expect(toastMock.success).toHaveBeenCalledWith("Saved.");
  });

  it("removes, closing the confirmation; a failed removal shows the fallback message", async () => {
    const { hook } = setup();
    act(() => hook.result.current.setConfirmOpen(true));
    await act(() => hook.result.current.onRemove());
    expect(hook.result.current.confirmOpen).toBe(false);
    expect(hook.result.current.announcement).toBe("Removed.");
    expect(toastMock.success).toHaveBeenCalledWith("Removed.");

    const failing = setup({ remove: vi.fn(async () => ({ error: { status: 500 } })) });
    await act(() => failing.hook.result.current.onRemove());
    expect(failing.hook.result.current.error).toBe("Could not remove.");
  });
});
