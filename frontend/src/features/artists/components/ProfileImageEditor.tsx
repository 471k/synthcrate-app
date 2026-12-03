import { lazy, Suspense, useRef, useState } from "react";
import { ImagePlus, Loader2, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/shared/components/ui/button";
import { suspendedButtonProps } from "@/features/artists/suspendedCreator";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { UnsavedChangesGuard } from "@/shared/components/UnsavedChangesGuard";
import { extractErrorMessage } from "@/shared/utils/extractErrorMessage";
import { putWithProgress } from "@/shared/utils/putWithProgress";
import { cn } from "@/shared/utils/cn";
import {
  useCompleteProfileImageUploadMutation,
  useRemoveProfileImageMutation,
  useStartProfileImageUploadMutation,
  type ProfileImageKind,
} from "../artistsApi";
import { ACCEPTED_IMAGE_TYPES, ImageRejected, checkImageFile, prepareImage, type PixelArea } from "@/shared/utils/prepareImage";

// CV9: the crop dialog (and react-easy-crop) loads only when a file is picked.
const ImageCropDialog = lazy(() => import("@/shared/components/ImageCropDialog"));

/** The largest output per kind, in pixels; a smaller crop is never upscaled (D16 CP4). */
const PROFILE_IMAGE_OUTPUT: Record<ProfileImageKind, { width: number; height: number }> = {
  photo:  { width: 800,  height: 800 },
  header: { width: 2400, height: 600 },
};

type Phase = "idle" | "preparing" | "uploading" | "saving";

const COPY: Record<ProfileImageKind, {
  heading: string; empty: string; upload: string; alt: string; removeTitle: string; removeBody: string; saved: string; removed: string; cropTitle: string;
}> = {
  photo: {
    cropTitle: "Frame your profile photo",
    heading: "Profile photo",
    empty: "No photo yet",
    upload: "Upload photo",
    alt: "Your profile photo",
    removeTitle: "Remove your profile photo?",
    removeBody: "Your public page will show your initials instead.",
    saved: "Profile photo updated.",
    removed: "Profile photo removed.",
  },
  header: {
    cropTitle: "Frame your header image",
    heading: "Header image",
    empty: "No header image yet",
    upload: "Upload header",
    alt: "Your header image",
    removeTitle: "Remove your header image?",
    removeBody: "Your public page will show no banner.",
    saved: "Header image updated.",
    removed: "Header image removed.",
  },
};

const FALLBACK_ERROR = "Upload failed. Try again.";

/**
 * One profile image (D16 P4): the photo (square, shown round) or the header (a 4:1 strip). Pick a file → frame it in the
 * crop dialog (D18 P5) → the browser crops, resizes and re-encodes it (which drops location and camera data) → start →
 * PUT with progress → complete.
 * Remove asks first. Shown to the profile's owner and to admins; the server's OwnershipGuard enforces the same.
 */
/** `suspended` (SF4, D29): the owner is suspended, so upload and remove are disabled and described by the suspended notice. */
export function ProfileImageEditor({ artistId, kind, imageUrl, suspended = false }: { artistId: string; kind: ProfileImageKind; imageUrl: string | null; suspended?: boolean }) {
  const copy = COPY[kind];
  const [startUpload] = useStartProfileImageUploadMutation();
  const [completeUpload] = useCompleteProfileImageUploadMutation();
  const [removeImage, { isLoading: isRemoving }] = useRemoveProfileImageMutation();
  const [phase, setPhase] = useState<Phase>("idle");
  const [progress, setProgress] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [cropFile, setCropFile] = useState<File | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const abortRef = useRef<AbortController | null>(null);
  const busy = phase !== "idle" || isRemoving;
  const inputId = `profile-image-${kind}`;

  function finish(message: string | null) {
    setPhase("idle");
    setProgress(0);
    abortRef.current = null;
    if (inputRef.current) inputRef.current.value = "";
    if (message) setError(message);
  }

  /** A picked file: checked for type and size, then framed in the crop dialog. */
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
      prepared = await prepareImage(file, { area, output: PROFILE_IMAGE_OUTPUT[kind] });
    } catch (e) {
      finish(e instanceof ImageRejected ? e.message : FALLBACK_ERROR);
      return;
    }

    const started = await startUpload({ id: artistId, kind, contentType: "image/jpeg" });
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
    const completed = await completeUpload({ id: artistId, kind, uploadId: started.data.uploadId });
    if ("error" in completed) {
      finish(extractErrorMessage(completed.error, FALLBACK_ERROR));
      return;
    }
    finish(null);
    setAnnouncement(copy.saved);
    toast.success(copy.saved);
  }

  async function onRemove() {
    setConfirmOpen(false);
    setError(null);
    setAnnouncement("");
    const result = await removeImage({ id: artistId, kind });
    if ("error" in result) {
      setError(extractErrorMessage(result.error, "The image couldn't be removed. Try again."));
      return;
    }
    setAnnouncement(copy.removed);
    toast.success(copy.removed);
  }

  return (
    <section aria-labelledby={`${inputId}-heading`} className="space-y-3">
      <h3 id={`${inputId}-heading`} className="text-sm font-semibold">{copy.heading}</h3>

      {imageUrl ? (
        <img
          src={imageUrl}
          alt={copy.alt}
          className={cn(
            "bg-muted object-cover",
            kind === "photo" ? "h-24 w-24 rounded-full" : "aspect-[4/1] w-full rounded-lg",
          )}
        />
      ) : (
        <div
          className={cn(
            "flex items-center justify-center bg-muted text-xs text-muted-foreground text-center",
            kind === "photo" ? "h-24 w-24 rounded-full p-2" : "aspect-[4/1] w-full rounded-lg",
          )}
        >
          {copy.empty}
        </div>
      )}

      <div className="flex flex-wrap items-center gap-2">
        <input
          id={inputId}
          ref={inputRef}
          type="file"
          accept={ACCEPTED_IMAGE_TYPES.join(",")}
          className="sr-only"
          tabIndex={-1}
          aria-hidden="true"
          disabled={busy || suspended}
          onChange={(e) => { const f = e.target.files?.[0]; if (f) onFile(f); }}
        />
        <Button type="button" variant="outline" size="sm" className="min-h-11 gap-1.5" disabled={busy || cropFile !== null}
          onClick={() => inputRef.current?.click()} {...suspendedButtonProps(suspended)}>
          {phase === "idle"
            ? <ImagePlus className="h-4 w-4" aria-hidden="true" />
            : <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
          {copy.upload}
        </Button>
        {imageUrl && (
          <Button type="button" variant="ghost" size="sm" className="min-h-11 gap-1.5" disabled={busy}
            onClick={() => setConfirmOpen(true)} {...suspendedButtonProps(suspended)}>
            <Trash2 className="h-4 w-4" aria-hidden="true" />
            Remove
          </Button>
        )}
        {phase === "uploading" && (
          <Button type="button" variant="ghost" size="sm" className="min-h-11" onClick={() => abortRef.current?.abort()}>
            Cancel upload
          </Button>
        )}
      </div>

      {phase === "preparing" && <p className="text-xs text-muted-foreground">Preparing the image…</p>}
      {phase === "uploading" && (
        <div
          role="progressbar"
          aria-label={`${copy.heading} upload progress`}
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={progress}
          className="h-2 w-full overflow-hidden rounded-full bg-muted"
        >
          <div className="h-full bg-primary transition-[width]" style={{ width: `${progress}%` }} />
        </div>
      )}
      {phase === "saving" && <p className="text-xs text-muted-foreground">Saving…</p>}
      {error && <p className="text-sm text-destructive-text" role="alert">{error}</p>}
      <LiveAnnouncement message={announcement} />
      <UnsavedChangesGuard when={phase === "uploading" || phase === "saving"} />

      {cropFile && (
        <Suspense fallback={<p className="text-xs text-muted-foreground" role="status">Loading editor…</p>}>
          <ImageCropDialog
            file={cropFile}
            aspect={kind === "photo" ? 1 : 4}
            shape={kind === "photo" ? "round" : "rect"}
            title={copy.cropTitle}
            onConfirm={(area) => void onCropConfirm(area)}
            onCancel={onCropCancel}
          />
        </Suspense>
      )}

      <AlertDialog open={confirmOpen} onOpenChange={setConfirmOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{copy.removeTitle}</AlertDialogTitle>
            <AlertDialogDescription>{copy.removeBody}</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep it</AlertDialogCancel>
            <AlertDialogAction
              className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
              onClick={() => void onRemove()}
            >
              Remove
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </section>
  );
}
