/**
 * SF4 (D29): a suspended creator's pages are read-only. The banner sits at the top of My Tracks, a track's page and
 * the profile editor; every write control there stays visible but disabled and points at it with aria-describedby,
 * so the reason is read with the control (frontend.md "Component states", disabled-with-explanation). The server's
 * refusal (403, CatalogOwnershipGuard.EnsureNotSuspended) is unchanged: this only stops the UI offering what fails.
 */
export const SUSPENDED_NOTICE_ID = "creator-suspended-notice";

/** The short reason a disabled button shows on hover and focus; the banner holds the full sentence. */
export const SUSPENDED_REASON = "Not available while your account is suspended.";

/** Props for a write `Button` while the creator is suspended: focusable, explained, described by the banner. */
export function suspendedButtonProps(suspended: boolean): { disabledReason?: string; "aria-describedby"?: string } {
  return suspended ? { disabledReason: SUSPENDED_REASON, "aria-describedby": SUSPENDED_NOTICE_ID } : {};
}

/** Props for a native field or file input while the creator is suspended. */
export function suspendedFieldProps(suspended: boolean): { disabled?: true; "aria-describedby"?: string } {
  return suspended ? { disabled: true, "aria-describedby": SUSPENDED_NOTICE_ID } : {};
}
