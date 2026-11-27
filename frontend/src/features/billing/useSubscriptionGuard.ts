import { useAppSelector } from "@/app/hooks";
import { Role } from "@/shared/types/roles";
import { useGetSubscriptionQuery } from "./billingApi";
import { FEATURES } from "@/shared/config/features";
import type { SubscriptionResponse } from "./billing.types";

const READ_ONLY_STATUSES = new Set<SubscriptionResponse["status"]>([
  "GracePeriod",
  "PastDue",
  "Cancelled",
]);

/** Why writes are off. The support-session and studio-suspension causes went with the studio features (Phi,
 * 2026-11-25); only the dormant subscription remains. */
export type ReadOnlyCause = "subscription" | null;

export function useSubscriptionGuard() {
  const role    = useAppSelector((s) => s.auth.role);
  const isOwner = role === Role.LabelManager;

  // Skipped while Billing is off: its endpoint is not mapped then (P4), so the call could only fail, and with no
  // subscription to read nothing is read-only.
  const { data: sub }    = useGetSubscriptionQuery(undefined, { skip: !isOwner || !FEATURES.billing });
  const subscriptionReadOnly = isOwner && !!sub && READ_ONLY_STATUSES.has(sub.status);
  const cause: ReadOnlyCause = subscriptionReadOnly ? "subscription" : null;

  return { isReadOnly: cause !== null, cause, status: sub?.status };
}
