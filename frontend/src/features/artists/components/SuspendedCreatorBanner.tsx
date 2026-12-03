import { ShieldOff } from "lucide-react";
import { Link } from "react-router-dom";

import { SUSPENDED_NOTICE_ID } from "../suspendedCreator";

/** SF4 (D29): the read-only notice for a suspended creator; see suspendedCreator.ts. */
export function SuspendedCreatorBanner() {
  return (
    <div
      id={SUSPENDED_NOTICE_ID}
      role="status"
      className="flex items-start gap-3 rounded-lg border border-amber-500/30 bg-amber-500/10 p-4 text-sm text-warning-text"
    >
      <ShieldOff className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <p>
        Your creator account is suspended, so you can't create, upload, publish, edit or delete anything right now. You
        can still read your moderation notices and appeal.{" "}
        <Link to="/creator/moderation" className="font-medium underline underline-offset-4">Moderation notices</Link>
      </p>
    </div>
  );
}
