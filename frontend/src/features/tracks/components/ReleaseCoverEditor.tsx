import { lazy, Suspense } from "react";
import { ImagePlus, Loader2, Trash2 } from "lucide-react";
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
import { useCroppedImageUpload } from "@/shared/hooks/useCroppedImageUpload";
import { ACCEPTED_IMAGE_TYPES, prepareImage } from "@/shared/utils/prepareImage";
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

/**
 * A release's cover on the creator's catalog card (PD33, D18 P5): the current cover or "No cover yet"; "Upload cover" →
 * crop dialog (square) → the browser crops, resizes and re-encodes it (dropping location and camera data) → start →
 * PUT with progress → complete. Remove asks first. The server's CatalogOwnershipGuard and suspension check apply as
 * for every catalog write; for a suspended creator the controls stay visible but disabled, described by the suspended
 * notice (SF4, D29).
 */
/**
 * `suspended` (SF4, D29): the owner is suspended, so upload and remove are disabled and described by the suspended notice.
 * `locked` (PD75): the release is taken down, so only the cover is shown, with no controls (the notice explains why).
 */
export function ReleaseCoverEditor({ releaseId, releaseTitle, coverUrl, suspended = false, locked = false }: { releaseId: string; releaseTitle: string; coverUrl: string | null; suspended?: boolean; locked?: boolean }) {
  if (locked) {
    return (
      <div className="flex flex-wrap items-start gap-3">
        <CoverArt url={coverUrl} size="md" releaseTitle={releaseTitle} placeholderKey={releaseId} />
        {!coverUrl && <p className="text-sm text-muted-foreground">No cover</p>}
      </div>
    );
  }
  return <ReleaseCoverControls releaseId={releaseId} releaseTitle={releaseTitle} coverUrl={coverUrl} suspended={suspended} />;
}

function ReleaseCoverControls({ releaseId, releaseTitle, coverUrl, suspended }: { releaseId: string; releaseTitle: string; coverUrl: string | null; suspended: boolean }) {
  const [startUpload] = useStartReleaseCoverUploadMutation();
  const [completeUpload] = useCompleteReleaseCoverUploadMutation();
  const [removeCover, { isLoading: isRemoving }] = useRemoveReleaseCoverMutation();
  // SF6 (D29): the shared crop-and-upload flow; this editor keeps its markup, copy and endpoints.
  const {
    phase, progress, error, announcement, cropFile, confirmOpen, setConfirmOpen, inputRef,
    openPicker, onFile, onCropCancel, onCropConfirm, cancelUpload, onRemove,
  } = useCroppedImageUpload({
    prepare: (file, area) => prepareImage(file, { area, output: COVER_OUTPUT, minSourcePx: COVER_MIN_SOURCE_PX, tooSmallMessage: COVER_TOO_SMALL }),
    start: () => startUpload({ releaseId, contentType: "image/jpeg" }),
    complete: (uploadId) => completeUpload({ releaseId, uploadId }),
    remove: () => removeCover(releaseId),
    messages: { saved: "Cover updated.", removed: "Cover removed.", removeFailed: "The cover couldn't be removed. Try again." },
  });
  const busy = phase !== "idle" || isRemoving || cropFile !== null;
  const inputId = `release-cover-${releaseId}`;

  return (
    <div className="flex flex-wrap items-start gap-3">
      <CoverArt url={coverUrl} size="md" releaseTitle={releaseTitle} placeholderKey={releaseId} />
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
            aria-label={`Upload cover for ${releaseTitle}`} onClick={openPicker} {...suspendedButtonProps(suspended)}>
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
            <Button type="button" variant="ghost" size="sm" className="min-h-11" onClick={cancelUpload}>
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
