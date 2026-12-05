import { ShieldAlert } from "lucide-react";
import { Link } from "react-router-dom";

/**
 * PD75 (a): a release taken down by moderation, and its tracks, are read-only for their owner until the decision is
 * reversed (an upheld appeal or an admin restore). The views show the work without their edit controls, and this
 * notice says why. The server refuses any write anyway (409, CatalogModerationLock); its message is the same sentence.
 * The wording is a placeholder until Marketing reviews it.
 */
export function TakenDownNotice({ id, what = "release" }: { id?: string; what?: "release" | "track" }) {
  return (
    <div
      id={id}
      role="status"
      className="flex items-start gap-3 rounded-lg border border-amber-500/30 bg-amber-500/10 p-4 text-sm text-warning-text"
    >
      <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <p>
        {what === "release"
          ? "This release was taken down by moderation, so it can't be changed."
          : "This track, or its release, was taken down by moderation, so it can't be changed."}{" "}
        You can appeal the decision from{" "}
        <Link to="/creator/moderation" className="font-medium underline underline-offset-4">Moderation notices</Link>.
      </p>
    </div>
  );
}
