import type { NotificationPreviewLink } from "./notification.types";

/**
 * D32 (PD49, EP5): how an email's body is shown. "link": the API serves the stored HTML as its own document, loaded
 * through a single-use link in a sandboxed frame (its own narrow Content-Security-Policy). "fallback": the link
 * couldn't be made (503: no signing key; or a network error), so the stored HTML is shown inline as before, with a
 * note. "notFound": the email is gone.
 */
export type EmailPreviewState =
  | { kind: "loading" }
  | { kind: "link"; url: string }
  | { kind: "fallback" }
  | { kind: "notFound" };

/** The parts of the preview-link mutation's result this reads. */
interface PreviewLinkResult {
  isSuccess:     boolean;
  isError:       boolean;
  data?:         NotificationPreviewLink;
  error?:        unknown;
  originalArgs?: string;
}

function statusOf(error: unknown): unknown {
  return typeof error === "object" && error !== null && "status" in error ? error.status : undefined;
}

/** The state for the open email: a result for another email (or none yet) still counts as loading. */
export function emailPreviewState(result: PreviewLinkResult, logId: string | undefined): EmailPreviewState {
  if (!logId || result.originalArgs !== logId) return { kind: "loading" };
  if (result.isSuccess && result.data) return { kind: "link", url: result.data.url };
  if (result.isError) return statusOf(result.error) === 404 ? { kind: "notFound" } : { kind: "fallback" };
  return { kind: "loading" };
}
