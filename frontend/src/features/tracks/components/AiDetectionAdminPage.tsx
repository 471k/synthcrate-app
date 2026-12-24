import { useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ScanSearch, TriangleAlert } from "lucide-react";
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { Alert, AlertDescription, AlertTitle } from "@/shared/components/ui/alert";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/shared/components/ui/sheet";
import { DataTable, type ColumnDef } from "@/shared/components/DataTable";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  apiErrorMessage,
  useGetAiDetectionStatusQuery,
  useGetAiScanQuery,
  useGetAiScansQuery,
  useRescanTrackMutation,
  useSetAiScoreVisibilityMutation,
} from "../tracksApi";
import type { AdminAiScan, AiDetectionStatus, AiScanStatus } from "../tracks.types";

const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";
const STATUSES: AiScanStatus[] = ["Pending", "Running", "Completed", "Failed", "Skipped"];
const TRIGGER_LABELS: Record<AdminAiScan["trigger"], string> = {
  Upload: "Upload", Rescan: "Rescan", AdminRequest: "Admin request", CreatorReviewRequest: "Creator review",
};
const PREDICTION_LABELS: Record<NonNullable<AdminAiScan["prediction"]>, string> = {
  HumanMade: "Human-made", PureAi: "Fully AI", ProcessedAi: "AI, processed",
};

function when(iso: string | null): string {
  return iso ? new Date(iso).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" }) : "—";
}

function pct(value: number | null): string {
  return value === null ? "—" : `${Math.round(value)}%`;
}

/** The status card (AI detection P6.1): switches, usage against limits, backlog and whether a full rescan fits. */
function StatusCard({ status }: { status: AiDetectionStatus }) {
  const rows: [string, string][] = [
    ["Detection", status.enabled ? (status.configured ? "On and configured" : "On, but not configured (scans wait)") : "Off"],
    ["Vendor", status.vendor === "ShLabs" ? "SH Labs" : status.vendor],
    ["Used today", `${status.usedToday} of ${status.limitPerDay}`],
    ["Used this month", `${status.usedThisMonth} of ${status.limitPerMonth}`],
    ["Vendor reports remaining", status.vendorRemainingDaily === null ? "—" : `${status.vendorRemainingDaily} today, ${status.vendorRemainingMonthly ?? "—"} this month`],
    ["Paused until", status.pausedUntil ? when(status.pausedUntil) : "Not paused"],
    ["Pending scans", String(status.pending)],
    ["Failed in the last 7 days", String(status.failedLast7Days)],
    ["Tracks in scope", String(status.tracksInScope)],
    ["Rescan interval", `${status.rescanIntervalDays} days`],
    ["Backlog fits the rescan interval", status.backlogFitsInterval ? "Yes" : "No"],
  ];
  return (
    <Card>
      <CardHeader><CardTitle className="text-base">Status</CardTitle></CardHeader>
      <CardContent className="space-y-3">
        <dl className="grid grid-cols-1 gap-x-6 gap-y-1 text-sm page-sm:grid-cols-[auto_1fr]">
          {rows.map(([k, v]) => (
            <div key={k} className="contents">
              <dt className="text-muted-foreground">{k}</dt>
              <dd className="tabular-nums">{v}</dd>
            </div>
          ))}
        </dl>
        {!status.backlogFitsInterval && (
          <p className="text-sm text-warning-text">
            {status.fullRescanDays !== null
              ? `At the current limit, a full rescan takes about ${status.fullRescanDays} days. `
              : "At the current limit, uploads alone use the whole daily allowance. "}
            Raise the plan limit or lengthen AiDetection:RescanIntervalDays.
          </p>
        )}
      </CardContent>
    </Card>
  );
}

/** The drawer: every stored field and the raw vendor response. */
function ScanDrawer({ id }: { id: string }) {
  const { data, isLoading, isError, refetch } = useGetAiScanQuery(id);
  const [copied, setCopied] = useState("");
  if (isLoading) return <p className="text-sm text-muted-foreground" role="status">Loading the scan…</p>;
  if (isError || !data) {
    return (
      <div role="alert" className="space-y-2 text-sm">
        <p className="text-destructive-text">The scan could not be loaded.</p>
        <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
      </div>
    );
  }
  const s = data.scan;
  const fields: [string, string][] = [
    ["Track", s.trackTitle], ["Creator", s.creatorName], ["Trigger", TRIGGER_LABELS[s.trigger]], ["Status", s.status],
    ["Attempts", String(s.attempts)], ["Requested", when(s.requestedAt)], ["Started", when(s.startedAt)],
    ["Completed", when(s.completedAt)], ["Next attempt", when(s.nextAttemptAt)], ["Detector version", s.vendorModelVersion ?? "—"],
    ["Audio source", s.audioSource ?? "—"], ["Duration", s.durationSeconds === null ? "—" : `${s.durationSeconds} s`],
    ["Analysed", s.analyzedDurationSeconds === null ? "—" : `${s.analyzedDurationSeconds} s`],
    ["AI involvement", pct(s.aiInvolvementPercent)], ["Windows (AI / all)", s.windowCount === null ? "—" : `${s.aiWindowCount} / ${s.windowCount}`],
    ["Mean window score", s.meanWindowAiScore === null ? "—" : String(s.meanWindowAiScore)], ["Window threshold", s.chunkThresholdUsed === null ? "—" : String(s.chunkThresholdUsed)],
    ["Certainty AI", pct(s.probabilityAi)], ["Confidence", pct(s.confidence)], ["Verdict", s.prediction ? PREDICTION_LABELS[s.prediction] : "—"],
    ["Likely generator", s.mostLikelyGenerator ?? "—"], ["Vocals AI", pct(s.vocalsAiProbability)], ["Instrumental AI", pct(s.instrumentalAiProbability)],
    ["Failure", s.failureCode ?? "—"], ["Public score", s.scoreHidden ? `Hidden: ${s.scoreHiddenReason ?? ""}` : "Shown"],
  ];
  async function copy() {
    try {
      await navigator.clipboard.writeText(data?.vendorResponseJson ?? "");
      setCopied("Response copied.");
    } catch {
      setCopied("Copying isn't available here; select the text instead.");
    }
  }
  return (
    <div className="space-y-4">
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        {fields.map(([k, v]) => (
          <div key={k} className="contents">
            <dt className="text-muted-foreground">{k}</dt>
            <dd className="break-words">{v}</dd>
          </div>
        ))}
      </dl>
      <div className="space-y-2">
        <div className="flex items-center justify-between gap-2">
          <h3 className="text-sm font-semibold">Vendor response</h3>
          <Button variant="outline" className="min-h-11" disabledReason={data.vendorResponseJson ? null : "No response is stored for this scan."} onClick={() => void copy()}>
            Copy
          </Button>
        </div>
        <pre className="max-h-80 overflow-auto rounded-md border bg-muted p-3 font-mono text-xs" tabIndex={0} aria-label="Vendor response JSON">
          {data.vendorResponseJson ?? "No response stored."}
        </pre>
        <LiveAnnouncement message={copied} />
      </div>
    </div>
  );
}

type PendingAction = { kind: "rescan" | "hide" | "show"; scan: AdminAiScan };

/**
 * The admin AI detection page at `/platform/ai-detection` (AI detection P6.1): the launch checklist banner while Legal
 * has not reviewed the vendor's data terms (AD7, not dismissible), the status card, and the scans table with a drawer
 * and two audited row actions (rescan; hide or show the public score).
 */
export function AiDetectionAdminPage() {
  const [params, setParams] = useSearchParams();
  const trackId = params.get("trackId") ?? undefined;
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<string | null>(null);
  const [pending, setPending] = useState<PendingAction | null>(null);
  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState("");
  const [announcement, setAnnouncement] = useState("");
  // These dialogs open from row buttons, not an AlertDialogTrigger, so Radix has no trigger to return focus to on close.
  const openerRef = useRef<HTMLElement | null>(null);

  function openAction(action: PendingAction, opener: HTMLElement) {
    openerRef.current = opener;
    setPending(action);
  }

  const statusQuery = useGetAiDetectionStatusQuery();
  const scans = useGetAiScansQuery({ status: status || undefined, trackId, page });
  const [rescan, rescanState] = useRescanTrackMutation();
  const [setVisibility, visibilityState] = useSetAiScoreVisibilityMutation();
  const busy = rescanState.isLoading || visibilityState.isLoading;

  function closeDialog() {
    setPending(null);
    setReason("");
    setReasonError("");
  }

  async function onConfirm() {
    if (!pending) return;
    const { kind, scan } = pending;
    if (kind === "hide" && !reason.trim()) {
      setReasonError("Give a reason for hiding the score.");
      return;
    }
    closeDialog();
    setAnnouncement("");
    const result = kind === "rescan"
      ? await rescan(scan.trackId)
      : await setVisibility({ trackId: scan.trackId, hidden: kind === "hide", reason: kind === "hide" ? reason.trim() : undefined });
    if ("error" in result) {
      setAnnouncement(apiErrorMessage(result.error, "That didn't work. Try again."));
      return;
    }
    setAnnouncement(kind === "rescan" ? `A new scan is queued for "${scan.trackTitle}".`
      : kind === "hide" ? `The AI score on "${scan.trackTitle}" is hidden from its public page.`
      : `The AI score on "${scan.trackTitle}" is public again.`);
  }

  const columns: ColumnDef<AdminAiScan>[] = [
    { header: "Track", cell: (s) => <Link to={`/track/${s.trackSlug}`} className="font-medium underline-offset-2 hover:underline">{s.trackTitle}</Link> },
    { header: "Trigger", cell: (s) => TRIGGER_LABELS[s.trigger] },
    { header: "Status", cell: (s) => s.status },
    { header: "Involvement", cell: (s) => pct(s.aiInvolvementPercent) },
    { header: "Verdict", cell: (s) => (s.prediction ? PREDICTION_LABELS[s.prediction] : "—") },
    { header: "Confidence", cell: (s) => pct(s.confidence) },
    { header: "Generator", cell: (s) => s.mostLikelyGenerator ?? "—" },
    { header: "Requested", cell: (s) => when(s.requestedAt) },
    { header: "Completed", cell: (s) => when(s.completedAt) },
    { header: "Actions", cell: (s) => rowActions(s) },
  ];

  // A render function, not a nested component, so the rows don't remount on every render.
  function rowActions(scan: AdminAiScan) {
    return (
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" className="min-h-11" onClick={() => setSelected(scan.id)}>Details</Button>
        <Button variant="outline" className="min-h-11" loading={busy} onClick={(e) => openAction({ kind: "rescan", scan }, e.currentTarget)}>Rescan now</Button>
        <Button variant="outline" className="min-h-11" loading={busy} onClick={(e) => openAction({ kind: scan.scoreHidden ? "show" : "hide", scan }, e.currentTarget)}>
          {scan.scoreHidden ? "Show public score" : "Hide public score"}
        </Button>
      </div>
    );
  }

  const data = scans.data;
  const pageCount = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div className="space-y-6 px-4 py-6">
      <header className="space-y-1">
        <h1 className="font-display text-xl font-bold tracking-tight">AI Detection</h1>
        <p className="text-sm text-muted-foreground">Scan results for every track, the vendor quota and backlog, and the controls for disputed scores. Detection never removes or ranks anything.</p>
      </header>

      {statusQuery.data && !statusQuery.data.vendorTermsReviewed && (
        <Alert variant="destructive">
          <TriangleAlert className="h-4 w-4" aria-hidden="true" />
          <AlertTitle>Before launch</AlertTitle>
          <AlertDescription>
            Legal must review SH Labs&apos; data terms (retention, deletion, training on uploads). Creators&apos; audio is sent to SH Labs for every scan.
          </AlertDescription>
        </Alert>
      )}

      {statusQuery.isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the status…</p>}
      {statusQuery.isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The status could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void statusQuery.refetch()}>Try again</Button>
        </div>
      )}
      {statusQuery.data && <StatusCard status={statusQuery.data} />}

      <section aria-labelledby="ai-scans-heading" className="space-y-3">
        <h2 id="ai-scans-heading" className="text-base font-semibold">Scans</h2>
        <div className="flex flex-wrap items-end gap-3">
          <div className="w-48 space-y-1">
            <Label htmlFor="ai-scan-status">Status</Label>
            <select id="ai-scan-status" className={SELECT_CLASS} value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}>
              <option value="">All</option>
              {STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </div>
          {trackId && (
            <p className="text-sm">
              Showing one track&apos;s scans.{" "}
              <button type="button" className="min-h-11 text-link underline underline-offset-2" onClick={() => { params.delete("trackId"); setParams(params); setPage(1); }}>
                Show all tracks
              </button>
            </p>
          )}
        </div>

        {scans.isLoading && <p className="text-sm text-muted-foreground" role="status">Loading scans…</p>}
        {scans.isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">The scans could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void scans.refetch()}>Try again</Button>
          </div>
        )}
        {data && data.items.length === 0 && (
          <ResourceEmptyState icon={<ScanSearch className="h-10 w-10" />} heading="No scans yet"
            body="No scans yet. New uploads are scanned within minutes when detection is configured." />
        )}
        {data && data.items.length > 0 && (
          <>
            <DataTable
              columns={columns}
              data={data.items}
              keyExtractor={(s) => s.id}
              mobileCard={(s) => (
                <div className="space-y-2 text-sm">
                  <Link to={`/track/${s.trackSlug}`} className="font-medium underline-offset-2 hover:underline">{s.trackTitle}</Link>
                  <p className="text-muted-foreground">{TRIGGER_LABELS[s.trigger]} · {s.status} · {pct(s.aiInvolvementPercent)} AI · {when(s.requestedAt)}</p>
                  {rowActions(s)}
                </div>
              )}
            />
            {pageCount > 1 && (
              <div className="flex items-center gap-3 text-sm">
                <Button variant="outline" className="min-h-11" disabledReason={page <= 1 ? "This is the first page." : null} onClick={() => setPage((p) => p - 1)}>Previous</Button>
                <span>Page {page} of {pageCount}</span>
                <Button variant="outline" className="min-h-11" disabledReason={page >= pageCount ? "This is the last page." : null} onClick={() => setPage((p) => p + 1)}>Next</Button>
              </div>
            )}
          </>
        )}
        <LiveAnnouncement message={announcement} />
      </section>

      <Sheet open={selected !== null} onOpenChange={(open) => { if (!open) setSelected(null); }}>
        <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-xl">
          <SheetHeader>
            <SheetTitle>AI scan</SheetTitle>
            <SheetDescription>Every stored field and the detector&apos;s raw response.</SheetDescription>
          </SheetHeader>
          {selected && <ScanDrawer id={selected} />}
        </SheetContent>
      </Sheet>

      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) closeDialog(); }}>
        <AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); openerRef.current?.focus(); }}>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {pending?.kind === "rescan" ? "Queue a new scan for this track?" : pending?.kind === "hide" ? "Hide the AI score on this track's public page?" : "Show the AI score on this track's public page again?"}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {pending?.kind === "rescan" ? "It uses one request from today's quota." : pending?.kind === "hide" ? "The creator still sees it." : "Listeners see the latest score again."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          {pending?.kind === "hide" && (
            <div className="space-y-1">
              <Label htmlFor="ai-hide-reason">Reason</Label>
              <Textarea id="ai-hide-reason" value={reason} maxLength={300} aria-invalid={reasonError ? true : undefined}
                aria-describedby={reasonError ? "ai-hide-reason-error" : undefined} onChange={(e) => { setReason(e.target.value); setReasonError(""); }} />
              {reasonError && <p id="ai-hide-reason-error" className="text-sm text-destructive-text">{reasonError}</p>}
            </div>
          )}
          <AlertDialogFooter>
            <AlertDialogCancel className="min-h-11">Cancel</AlertDialogCancel>
            <Button className="min-h-11" onClick={() => void onConfirm()}>
              {pending?.kind === "rescan" ? "Rescan now" : pending?.kind === "hide" ? "Hide public score" : "Show public score"}
            </Button>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
