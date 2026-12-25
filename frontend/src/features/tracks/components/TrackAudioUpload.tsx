import { useRef, useState } from "react";
import { FileAudio, Loader2, Upload, X } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { CONFIRM_EMAIL_REASON } from "@/features/account/useEmailUnconfirmed";
import { SUSPENDED_NOTICE_ID } from "@/features/artists/suspendedCreator";
import { Label } from "@/shared/components/ui/label";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { UnsavedChangesGuard } from "@/shared/components/UnsavedChangesGuard";
import { putWithProgress } from "@/shared/utils/putWithProgress";
import {
  apiErrorMessage,
  useCompleteOriginalUploadMutation,
  useGetMyUploadQuotaQuery,
  useStartOriginalUploadMutation,
} from "../tracksApi";
import type { CreatorTrack } from "../tracks.types";
import { UploadQuotaSummary } from "./UploadQuotaSummary";

const ACCEPT = ".wav,.flac,.aif,.aiff,.mp3,audio/wav,audio/x-wav,audio/flac,audio/aiff,audio/x-aiff,audio/mpeg";

function formatMb(bytes: number): string {
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/**
 * The track's original audio (risk-areas P3.5): pick a file, see progress, cancel, and read a plain message for
 * every refusal (type, size, quotas, duplicates). The server decides the type from the file itself.
 */
/**
 * `suspended` (SF4, D29): the owner is suspended, so the file input is disabled and described by the suspended notice.
 * `emailUnconfirmed` (D68): a button that says why stands in for the file input, because a disabled input can't be focused.
 */
export function TrackAudioUpload({ track, suspended = false, emailUnconfirmed = false }: { track: CreatorTrack; suspended?: boolean; emailUnconfirmed?: boolean }) {
  const [startUpload] = useStartOriginalUploadMutation();
  const [completeUpload] = useCompleteOriginalUploadMutation();
  // Same cached read as the limits summary: a file over the size cap is refused before a start uses a daily upload.
  const { data: quota } = useGetMyUploadQuotaQuery();
  const [progress, setProgress] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const abortRef = useRef<AbortController | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const uploading = progress !== null;
  // A suspended creator's own reason comes first.
  const confirmFirst = emailUnconfirmed && !suspended;
  const canUpload = track.status === "Uploaded" || track.status === "Failed";

  async function onFile(file: File) {
    setError(null);
    setAnnouncement("");
    const knownMax = quota?.maxFileBytes;
    if (knownMax != null && file.size > knownMax) {
      setError(`That file is ${formatMb(file.size)}; the most allowed is ${formatMb(knownMax)}. It didn't use one of today's uploads.`);
      if (inputRef.current) inputRef.current.value = "";
      return;
    }
    const started = await startUpload(track.id);
    if ("error" in started) {
      setError(apiErrorMessage(started.error, "The upload could not be started. Please try again."));
      return;
    }
    if (file.size > started.data.maxBytes) {
      setError(`That file is ${formatMb(file.size)}; the most allowed is ${formatMb(started.data.maxBytes)}.`);
      return;
    }
    const controller = new AbortController();
    abortRef.current = controller;
    setProgress(0);
    try {
      const sent = await putWithProgress(started.data.uploadUrl, file, started.data.signedContentType, setProgress, controller.signal);
      if (!sent) {
        setAnnouncement("Upload cancelled.");
        return;
      }
      const completed = await completeUpload(track.id);
      if ("error" in completed) setError(apiErrorMessage(completed.error, "The file could not be checked. Please try again."));
      else setAnnouncement("Audio uploaded. It is being checked.");
    } catch {
      setError("The file didn't finish uploading. Check your connection and try again.");
    } finally {
      setProgress(null);
      abortRef.current = null;
      if (inputRef.current) inputRef.current.value = "";
    }
  }

  return (
    <section aria-labelledby="audio-heading" className="space-y-3" data-tour="creator-upload">
      <h2 id="audio-heading" className="text-base font-semibold">Audio</h2>
      {track.originalBytes ? (
        <p className="flex items-center gap-2 text-sm">
          <FileAudio className="h-4 w-4" aria-hidden="true" />
          {track.originalContentType ?? "Audio"} · {formatMb(track.originalBytes)}
          {track.inspectionPending && <span className="text-xs text-muted-foreground">(duration check pending)</span>}
        </p>
      ) : (
        <p className="text-sm text-muted-foreground">No audio uploaded yet. WAV, FLAC, AIFF or MP3.</p>
      )}
      {track.failureReason && <p className="text-sm text-destructive-text" role="alert">{track.failureReason}</p>}
      {track.publishBlockedReason && <p className="text-sm text-warning-text" role="status">{track.publishBlockedReason}</p>}

      {canUpload && confirmFirst && (
        <Button type="button" variant="outline" className="min-h-11" disabledReason={CONFIRM_EMAIL_REASON}>
          <Upload className="mr-2 h-4 w-4" aria-hidden="true" /> Upload audio
        </Button>
      )}
      {canUpload && !confirmFirst && (
        <div className="space-y-2">
          <Label htmlFor="track-audio-file">{track.originalBytes ? "Replace the audio file" : "Choose an audio file"}</Label>
          <input
            id="track-audio-file"
            ref={inputRef}
            type="file"
            accept={ACCEPT}
            disabled={uploading || suspended}
            aria-describedby={suspended ? SUSPENDED_NOTICE_ID : undefined}
            className="block w-full min-h-11 text-sm file:mr-3 file:min-h-11 file:rounded-md file:border file:px-3"
            onChange={(e) => { const f = e.target.files?.[0]; if (f) void onFile(f); }}
          />
        </div>
      )}

      {uploading && (
        <div className="space-y-2">
          <div className="flex items-center gap-2 text-sm">
            <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />
            <progress max={100} value={progress ?? 0} aria-label="Upload progress" className="h-2 flex-1" />
            <span aria-hidden="true">{progress}%</span>
          </div>
          <Button variant="outline" className="min-h-11" onClick={() => abortRef.current?.abort()}>
            <X className="mr-2 h-4 w-4" aria-hidden="true" /> Cancel upload
          </Button>
        </div>
      )}
      {error && <p className="text-sm text-destructive-text" role="alert">{error}</p>}
      <LiveAnnouncement message={announcement} />
      <UnsavedChangesGuard when={uploading} />
      <UploadQuotaSummary />
    </section>
  );
}
