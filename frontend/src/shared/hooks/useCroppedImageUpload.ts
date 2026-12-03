import { useRef, useState, type RefObject } from "react";
import { toast } from "sonner";
import { extractErrorMessage } from "@/shared/utils/extractErrorMessage";
import { putWithProgress } from "@/shared/utils/putWithProgress";
import { ImageRejected, checkImageFile, type PixelArea } from "@/shared/utils/prepareImage";

export type CroppedImagePhase = "idle" | "preparing" | "uploading" | "saving";

/** What an RTK Query mutation trigger resolves to, as far as this flow reads it. */
type Outcome<T> = { data: T } | { error: unknown };

/** The presigned upload the server starts: the PUT target and its limits (both image endpoints answer this shape). */
export interface StartedImageUpload {
  uploadUrl: string;
  uploadId: string;
  contentType: string;
  maxBytes: number;
}

export interface CroppedImageUploadOptions {
  /** Crops, resizes and re-encodes the picked file to the framed area (throws `ImageRejected` with a message). */
  prepare: (file: File, area: PixelArea) => Promise<Blob>;
  /** Starts the upload on the server (the editor's own endpoint). */
  start: () => Promise<Outcome<StartedImageUpload>>;
  /** Tells the server the PUT finished. */
  complete: (uploadId: string) => Promise<Outcome<unknown>>;
  /** Removes the current image. */
  remove: () => Promise<Outcome<unknown>>;
  messages: {
    /** Announced and toasted after a successful upload. */
    saved: string;
    /** Announced and toasted after a removal. */
    removed: string;
    /** Shown when the removal fails and the server gives no message. */
    removeFailed: string;
  };
}

export interface CroppedImageUpload {
  phase: CroppedImagePhase;
  progress: number;
  error: string | null;
  announcement: string;
  /** The file being framed in the crop dialog; null when the dialog is closed. */
  cropFile: File | null;
  confirmOpen: boolean;
  setConfirmOpen: (open: boolean) => void;
  inputRef: RefObject<HTMLInputElement | null>;
  /** Opens the hidden file input. */
  openPicker: () => void;
  /** A picked file: checked for type and size, then framed in the crop dialog. */
  onFile: (file: File) => void;
  onCropCancel: () => void;
  onCropConfirm: (area: PixelArea) => Promise<void>;
  cancelUpload: () => void;
  onRemove: () => Promise<void>;
}

const FALLBACK_ERROR = "Upload failed. Try again.";

/**
 * SF6 (D29): the pick → check → crop → prepare → start → PUT with progress → complete → remove flow shared by the
 * profile image editor (D16) and the release cover editor (D18). Each editor keeps its own markup, copy and endpoints
 * and passes them in; the states and their order are exactly what both editors did before.
 */
export function useCroppedImageUpload(options: CroppedImageUploadOptions): CroppedImageUpload {
  const { prepare, start, complete, remove, messages } = options;
  const [phase, setPhase] = useState<CroppedImagePhase>("idle");
  const [progress, setProgress] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [cropFile, setCropFile] = useState<File | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const abortRef = useRef<AbortController | null>(null);

  function finish(message: string | null) {
    setPhase("idle");
    setProgress(0);
    abortRef.current = null;
    if (inputRef.current) inputRef.current.value = "";
    if (message) setError(message);
  }

  function onFile(file: File) {
    setError(null);
    setAnnouncement("");
    try {
      checkImageFile(file);
    } catch (e) {
      finish(e instanceof ImageRejected ? e.message : FALLBACK_ERROR);
      return;
    }
    setCropFile(file);
  }

  function onCropCancel() {
    setCropFile(null);
    finish(null);
  }

  async function onCropConfirm(area: PixelArea) {
    const file = cropFile;
    setCropFile(null);
    if (!file) return;
    setPhase("preparing");
    let prepared: Blob;
    try {
      prepared = await prepare(file, area);
    } catch (e) {
      finish(e instanceof ImageRejected ? e.message : FALLBACK_ERROR);
      return;
    }

    const started = await start();
    if ("error" in started) {
      finish(extractErrorMessage(started.error, FALLBACK_ERROR));
      return;
    }
    if (prepared.size > started.data.maxBytes) {
      finish("That image is still too large after resizing. Try a smaller one.");
      return;
    }

    const controller = new AbortController();
    abortRef.current = controller;
    setPhase("uploading");
    try {
      const sent = await putWithProgress(started.data.uploadUrl, prepared, started.data.contentType, setProgress, controller.signal);
      if (!sent) {
        finish(null);
        setAnnouncement("Upload cancelled.");
        return;
      }
    } catch {
      finish(FALLBACK_ERROR);
      return;
    }

    setPhase("saving");
    const completed = await complete(started.data.uploadId);
    if ("error" in completed) {
      finish(extractErrorMessage(completed.error, FALLBACK_ERROR));
      return;
    }
    finish(null);
    setAnnouncement(messages.saved);
    toast.success(messages.saved);
  }

  async function onRemove() {
    setConfirmOpen(false);
    setError(null);
    setAnnouncement("");
    const result = await remove();
    if ("error" in result) {
      setError(extractErrorMessage(result.error, messages.removeFailed));
      return;
    }
    setAnnouncement(messages.removed);
    toast.success(messages.removed);
  }

  return {
    phase,
    progress,
    error,
    announcement,
    cropFile,
    confirmOpen,
    setConfirmOpen,
    inputRef,
    openPicker: () => inputRef.current?.click(),
    onFile,
    onCropCancel,
    onCropConfirm,
    cancelUpload: () => abortRef.current?.abort(),
    onRemove,
  };
}
