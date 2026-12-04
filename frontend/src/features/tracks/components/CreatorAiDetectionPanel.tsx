import { useRef, useState } from "react";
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
import { Button } from "@/shared/components/ui/button";
import { SUSPENDED_NOTICE_ID, SUSPENDED_REASON } from "@/features/artists/suspendedCreator";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage, useGetCreatorAiDetectionQuery, useRequestAiReviewMutation } from "../tracksApi";
import { VOCALS_LABELS, type AiDetectionState, type AiScanStatus, type CreatorAiDetection } from "../tracks.types";
import { AiDetectionPanel } from "./AiDetectionPanel";

/** Plain-language reasons for a failed scan, by the system failure code (never vendor text). */
const FAILURE_REASONS: Record<string, string> = {
  too_short: "Scan failed: the audio is shorter than 10 seconds.",
  unusable_audio: "Scan failed: the detector couldn't read this audio file.",
  unauthorized: "Scan failed: AI detection isn't set up correctly. An admin has been told.",
  rate_limited: "Scan failed: the detector was busy. It will be scanned again automatically.",
  vendor_error: "Scan failed: the detector had a problem. It will be scanned again automatically.",
  timeout: "Scan failed: the detector took too long. It will be scanned again automatically.",
  original_missing: "Scan skipped: the track has no uploaded audio.",
  not_configured: "Scan waiting: AI detection isn't configured yet.",
};

function statusChip(status: AiScanStatus | null, failureCode: string | null): string | null {
  if (status === "Pending") return "Scan queued";
  if (status === "Running") return "Scanning";
  if (status === "Failed" || status === "Skipped") return (failureCode && FAILURE_REASONS[failureCode]) ?? "Scan failed.";
  return null;
}

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" });
}

/**
 * PD70: what the creator is told about the public page, by the state listeners get. Hidden says nothing here: the
 * hidden-by-admin line above already does. Anything else keeps "This score is public on your track page."
 */
function listenerLine(state: AiDetectionState | undefined): string | null {
  if (state === "UnderReview") return `Listeners see "Detection under review." while an admin checks this scan.`;
  if (state === "Reviewed") return `Listeners see "Reviewed: the creator's declaration stands."`;
  if (state === "Hidden") return null;
  return "This score is public on your track page.";
}

function reviewDisabledReason(d: CreatorAiDetection): string | null {
  if (d.reviewRequestOpen) return "A review is already open for this track.";
  if (!d.hasCompletedScan) return "You can ask for a review once the track has been scanned.";
  return null;
}

/**
 * The creator's AI detection view on their track page (AI detection P5.3): the public block (shown even while an admin
 * hides it), declared vs detected side by side, the raw detector figures, the latest scan's status, the next automatic
 * rescan, and "Ask for a review".
 */
/** `suspended` (SF4, D29): "Ask for a review" is disabled and described by the suspended notice. */
export function CreatorAiDetectionPanel({ trackId, suspended = false }: { trackId: string; suspended?: boolean }) {
  const { data, isLoading, isError, refetch } = useGetCreatorAiDetectionQuery(trackId);
  const [requestReview, reviewState] = useRequestAiReviewMutation();
  const [confirming, setConfirming] = useState(false);
  const [announcement, setAnnouncement] = useState("");
  // The dialog opens from a plain button (no AlertDialogTrigger), so focus is returned to it by hand on close.
  const openerRef = useRef<HTMLButtonElement | null>(null);

  async function onConfirm() {
    setConfirming(false);
    setAnnouncement("");
    const result = await requestReview(trackId);
    if (!("error" in result)) setAnnouncement("Request sent. An admin will look at the new scan.");
  }

  return (
    <section aria-labelledby="creator-ai-detection-heading" className="space-y-3" data-tour="creator-ai-detection-panel">
      <h2 id="creator-ai-detection-heading" className="text-base font-semibold">AI detection</h2>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the AI detection result…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The AI detection result could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && (
        <div className="space-y-3">
          {!data.hasCompletedScan && data.latestStatus === null ? (
            <p className="text-sm text-muted-foreground">
              Not scanned yet: scans run within minutes of upload when detection is configured.
            </p>
          ) : (
            data.hasCompletedScan && <AiDetectionPanel detection={data.public} />
          )}

          {statusChip(data.latestStatus, data.latestFailureCode) && (
            <p className="inline-flex rounded-full border px-2.5 py-0.5 text-xs font-medium">
              {statusChip(data.latestStatus, data.latestFailureCode)}
            </p>
          )}

          {data.hiddenByAdmin && (
            <p className="text-sm text-warning-text">An admin hid this score from your public page while it&apos;s reviewed.</p>
          )}

          {data.hasCompletedScan && (
            <dl className="grid grid-cols-1 gap-x-4 gap-y-1 text-sm page-sm:grid-cols-[auto_1fr]">
              <dt className="text-muted-foreground">Declared</dt>
              <dd>
                {data.declaredGenerator ?? "Not declared"}
                {data.declaredVocals && <>, {VOCALS_LABELS[data.declaredVocals].toLowerCase()}</>}
              </dd>
              <dt className="text-muted-foreground">Detected</dt>
              <dd>
                {data.public.likelyGenerator ?? "No generator named"}
                {data.public.vocalsAiPercent !== null && <>, vocals {data.public.vocalsAiPercent}% AI</>}
              </dd>
              {data.probabilityAi !== null && (
                <>
                  <dt className="text-muted-foreground">Detector certainty that the track is AI</dt>
                  <dd className="tabular-nums">{Math.round(data.probabilityAi)}%</dd>
                </>
              )}
              {data.confidence !== null && (
                <>
                  <dt className="text-muted-foreground">Detector confidence</dt>
                  <dd className="tabular-nums">{Math.round(data.confidence)}%</dd>
                </>
              )}
            </dl>
          )}

          {data.nextRescanDue && <p className="text-sm text-muted-foreground">Next automatic rescan: {formatDate(data.nextRescanDue)}</p>}
          {listenerLine(data.listenerState) && <p className="text-sm text-muted-foreground">{listenerLine(data.listenerState)}</p>}

          {reviewState.error && (
            <p className="text-sm text-destructive-text" role="alert">
              {apiErrorMessage(reviewState.error, "The review could not be requested.")}
            </p>
          )}
          <Button
            variant="outline"
            className="min-h-11"
            loading={reviewState.isLoading}
            disabledReason={suspended ? SUSPENDED_REASON : reviewDisabledReason(data)}
            aria-describedby={suspended ? SUSPENDED_NOTICE_ID : undefined}
            onClick={(e) => { openerRef.current = e.currentTarget; setConfirming(true); }}
          >
            Ask for a review
          </Button>
          <LiveAnnouncement message={announcement} />

          <AlertDialog open={confirming} onOpenChange={setConfirming}>
            <AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); openerRef.current?.focus(); }}>
              <AlertDialogHeader>
                <AlertDialogTitle>Ask an admin to review this AI scan?</AlertDialogTitle>
                <AlertDialogDescription>
                  The track is scanned again and an admin looks at the result. Your public page keeps showing the current
                  score until then.
                </AlertDialogDescription>
              </AlertDialogHeader>
              <AlertDialogFooter>
                <AlertDialogCancel className="min-h-11">Cancel</AlertDialogCancel>
                <AlertDialogAction className="min-h-11" onClick={() => void onConfirm()}>Ask for a review</AlertDialogAction>
              </AlertDialogFooter>
            </AlertDialogContent>
          </AlertDialog>
        </div>
      )}
    </section>
  );
}
