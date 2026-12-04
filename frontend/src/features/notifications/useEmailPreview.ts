import { useState } from "react";
import { useCreateNotificationPreviewLinkMutation } from "./notificationsApi";
import { emailPreviewState, type EmailPreviewState } from "./emailPreview";
import type { NotificationLogResponse } from "./notification.types";

/**
 * D32 (PD49, EP5): the open notification and, for an email, a fresh single-use link to its preview. The link is
 * asked for from the open handler (never an effect), once per open; closing drops it.
 */
export function useEmailPreview() {
  const [selectedLog, setSelectedLog] = useState<NotificationLogResponse | null>(null);
  const [createPreviewLink, previewLink] = useCreateNotificationPreviewLinkMutation();

  function open(log: NotificationLogResponse) {
    setSelectedLog(log);
    if (log.channel === "Email") void createPreviewLink(log.id);
  }

  function close() {
    setSelectedLog(null);
    previewLink.reset();
  }

  const preview: EmailPreviewState = emailPreviewState(previewLink, selectedLog?.id);
  return { selectedLog, preview, open, close };
}
