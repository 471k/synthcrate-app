import { CheckCircle2, XCircle } from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/shared/components/ui/dialog";
import { ChannelBadge } from "./ChannelBadge";
import { formatDate } from "../notification.utils";
import type { NotificationLogResponse } from "../notification.types";
import type { EmailPreviewState } from "../emailPreview";

// allow-top-navigation-by-user-activation: SynthCrate's emails carry real links (verify your email, reset your
// password). Without it, clicking one tries to navigate *inside* the sandboxed frame, which the app's own
// anti-clickjacking headers then refuse to render, surfacing as a confusing "can't open this page" error instead of
// just opening the link. A real click is a user gesture, so this token only permits navigation the user asked for,
// like clicking a link in a real email client's preview pane.
const LINK_FRAME_SANDBOX = "allow-top-navigation-by-user-activation";

interface Props {
  log: NotificationLogResponse | null;
  /** Only read for an email. */
  preview?: EmailPreviewState;
  onClose: () => void;
}

function EmailBody({ log, preview }: { log: NotificationLogResponse; preview: EmailPreviewState }) {
  if (preview.kind === "loading") {
    return (
      <p role="status" className="flex h-[480px] items-center justify-center rounded border text-sm text-muted-foreground">
        Loading the email…
      </p>
    );
  }
  if (preview.kind === "notFound") {
    return (
      <p className="rounded border p-4 text-sm text-muted-foreground">This email is no longer available.</p>
    );
  }
  if (preview.kind === "link") {
    // The link frame: no scripts, no same origin (EP5). Its document comes with its own policy and no referrer.
    return (
      <iframe
        src={preview.url}
        title="Email preview"
        data-testid="email-body-iframe"
        tabIndex={-1}
        className="w-full rounded border bg-white"
        style={{ height: "480px" }}
        sandbox={LINK_FRAME_SANDBOX}
      />
    );
  }
  return (
    <>
      <p className="mb-2 text-xs text-muted-foreground">Showing a simplified preview.</p>
      <iframe
        srcDoc={log.body}
        title="Email body"
        data-testid="email-body-iframe"
        tabIndex={-1}
        className="w-full rounded border bg-white"
        style={{ height: "480px" }}
        sandbox="allow-same-origin allow-top-navigation-by-user-activation"
      />
    </>
  );
}

export function NotificationDetailModal({ log, preview = { kind: "fallback" }, onClose }: Props) {
  if (!log) return null;

  const date = log.sentAt ? formatDate(log.sentAt) : formatDate(log.createdAt);
  const recipient = log.recipientName
    ?? (log.recipientId ? `Recipient ID: ${log.recipientId.slice(0, 8)}…` : "No recipient recorded");

  return (
    <Dialog open={!!log} onOpenChange={(open) => { if (!open) onClose(); }}>
      <DialogContent className="max-w-2xl flex flex-col max-h-[85vh]">
        <DialogHeader>
          <div className="flex items-center gap-2 flex-wrap">
            <ChannelBadge channel={log.channel} />
            {log.isSuccess ? (
              <span className="inline-flex items-center gap-1 text-xs text-success-text dark:text-green-400">
                <CheckCircle2 className="h-3.5 w-3.5" />
                Delivered
              </span>
            ) : (
              <span className="inline-flex items-center gap-1 text-xs text-destructive-text">
                <XCircle className="h-3.5 w-3.5" />
                Failed
              </span>
            )}
          </div>
          <DialogTitle className="text-left mt-1 leading-snug">
            {log.subject
              ?? (log.channel === "Sms"
                  ? "SMS notification"
                  : log.channel === "Email"
                  ? "Email notification"
                  : "Notification")}
          </DialogTitle>
          <DialogDescription className="text-left">
            {recipient} · {date}
          </DialogDescription>
        </DialogHeader>

        <div className="flex-1 overflow-auto min-h-0 mt-2">
          {log.channel === "Email" ? (
            <EmailBody log={log} preview={preview} />
          ) : (
            <pre className="whitespace-pre-wrap text-sm text-foreground bg-muted/30 rounded p-4 min-h-[200px]">
              {log.body}
            </pre>
          )}
        </div>
      </DialogContent>
    </Dialog>
  );
}
