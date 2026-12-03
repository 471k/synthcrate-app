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
import { CoverArt } from "@/shared/components/CoverArt";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { UnsavedChangesGuard } from "@/shared/components/UnsavedChangesGuard";
import { extractErrorMessage } from "@/shared/utils/extractErrorMessage";
import { putWithProgress } from "@/shared/utils/putWithProgress";
import { ACCEPTED_IMAGE_TYPES, ImageRejected, checkImageFile, prepareImage, type PixelArea } from "@/shared/utils/prepareImage";
import {
  useCompleteReleaseCoverUploadMutation,
  useRemoveReleaseCoverMutation,
  useStartReleaseCoverUploadMutation,
} from "../tracksApi";

// CV9: the crop dialog (and react-easy-crop) loads only when a file is picked.
const ImageCropDialog = lazy(() => import("@/shared/components/ImageCropDialog"));

/** CV4: square, at most 3000×3000 out of the browser, and no source under Spotify's 640×640 floor. */
const COVER_OUTPUT = { width: 3000, height: 3000 } as const;
const COVER_MIN_SOURCE_PX = 640;
const COVER_TOO_SMALL = "This image is too small for a cover. Use at least 640×640 pixels; 1400×1400 or more looks best.";

const FALLBACK_ERROR = "Upload failed. Try again.";

type Phase = "idle" | "preparing" | "uploading" | "saving";

/**
 * A release's cover on the creator's catalog card (PD33, D18 P5): the current cover or "No cover yet"; "Upload cover" →
 * crop dialog (square) → the browser crops, resizes and re-encodes it (dropping location and camera data) → start →
 * PUT with progress → complete. Remove asks first. The server's CatalogOwnershipGuard and suspension check apply as
 * for every catalog write; for a suspended creator the controls stay visible but disabled, described by the suspended
 * notice (SF4, D29).
 */
/** `suspended` (SF4, D29): the owner is suspended, so upload and remove are disabled and described by the suspended notice. */
export function ReleaseCoverEditor({ releaseId, releaseTitle, coverUrl, suspended = false }: { releaseId: string; releaseTitle: string; coverUrl: string | null; suspended?: boolean }) {
  const [startUpload] = useStartReleaseCoverUploadMutation();
  const [completeUpload] = useCompleteReleaseCoverUploadMutation();
  const [removeCover, { isLoading: isRemoving }] = useRemoveReleaseCoverMutation();
  const [phase, setPhase] = useState<Phase>("idle");
  const [progress, setProgress] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [cropFile, setCropFile] = useState<File | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const abortRef = useRef<AbortController | null>(null);
  const busy = phase !== "idle" || isRemoving || cropFile !== null;
  const inputId = `release-cover-${releaseId}`;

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
      prepared = await prepareImage(file, { area, output: COVER_OUTPUT, minSourcePx: COVER_MIN_SOURCE_PX, tooSmallMessage: COVER_TOO_SMALL });
    } catch (e) {
      finish(e instanceof ImageRejected ? e.message : FALLBACK_ERROR);
      return;
    }

    const started = await startUpload({ releaseId, contentType: "image/jpeg" });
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
    const completed = await completeUpload({ releaseId, uploadId: started.data.uploadId });
    if ("error" in completed) {
      finish(extractErrorMessage(completed.error, FALLBACK_ERROR));
      return;
    }
    finish(null);
    setAnnouncement("Cover updated.");
    toast.success("Cover updated.");
  }

  async function onRemove() {
    setConfirmOpen(false);
    setError(null);
    setAnnouncement("");
    const result = await removeCover(releaseId);
    if ("error" in result) {
      setError(extractErrorMessage(result.error, "The cover couldn't be removed. Try again."));
      return;
    }
    setAnnouncement("Cover removed.");
    toast.success("Cover removed.");
  }

  return (
    <div className="flex flex-wrap items-start gap-3">
      <CoverArt url={coverUrl} size="md" releaseTitle={releaseTitle} />
      <div className="min-w-0 flex-1 space-y-2">
        {!coverUrl && <p className="text-sm text-muted-foreground">No cover yet</p>}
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
          <Button type="button" variant="outline" size="sm" className="min-h-11 gap-1.5" disabled={busy}
            aria-label={`Upload cover for ${releaseTitle}`} onClick={() => inputRef.current?.click()} {...suspendedButtonProps(suspended)}>
            {phase === "idle"
              ? <ImagePlus className="h-4 w-4" aria-hidden="true" />
              : <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
            Upload cover
          </Button>
          {coverUrl && (
            <Button type="button" variant="ghost" size="sm" className="min-h-11 gap-1.5" disabled={busy}
              aria-label={`Remove cover of ${releaseTitle}`} onClick={() => setConfirmOpen(true)} {...suspendedButtonProps(suspended)}>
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
            aria-label={`Cover upload progress for ${releaseTitle}`}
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
      </div>
      <LiveAnnouncement message={announcement} />
      <UnsavedChangesGuard when={phase === "uploading" || phase === "saving"} />

      {cropFile && (
        <Suspense fallback={<p className="text-xs text-muted-foreground" role="status">Loading editor…</p>}>
          <ImageCropDialog
            file={cropFile}
            aspect={1}
            title={`Frame the cover of ${releaseTitle}`}
            minSourcePx={COVER_MIN_SOURCE_PX}
            tooSmallMessage={COVER_TOO_SMALL}
            onConfirm={(area) => void onCropConfirm(area)}
            onCancel={onCropCancel}
          />
        </Suspense>
      )}

      <AlertDialog open={confirmOpen} onOpenChange={setConfirmOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Remove this cover?</AlertDialogTitle>
            <AlertDialogDescription>The release will show a placeholder.</AlertDialogDescription>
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
    </div>
  );
}
