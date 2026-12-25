import { useEffect } from "react";
import { useAppSelector } from "@/app/hooks";
import { Role } from "@/shared/types/roles";
import { useGetMyAccountQuery } from "./accountApi";

/** The short reason a blocked button shows; ConfirmEmailNotice, above the page, sends the link again. */
export const CONFIRM_EMAIL_REASON = "Confirm your email to upload and publish.";

/**
 * D68 (PD191): whether the signed-in creator still has to confirm their email before uploading and publishing. False
 * while it isn't known, so nothing is blocked by mistake: the server decides (403 EMAIL_NOT_CONFIRMED). Admins may do both.
 *
 * A confirmed email stays confirmed, so a "yes" in the token is enough. A "no" may be up to 15 minutes old, and is asked
 * again.
 */
export function useEmailUnconfirmed(): boolean {
  const confirmedInToken = useAppSelector((s) => s.auth.user?.emailVerified === true);
  const role = useAppSelector((s) => s.auth.role);
  const skip = confirmedInToken || role === null || role === Role.Admin;
  const { data: account } = useGetMyAccountQuery(undefined, { skip });
  return !skip && account?.emailConfirmed === false;
}

/**
 * While the notice shows: asks again whether the email is confirmed when the person comes back to this tab. The link
 * usually opens in another one. Approved useEffect: DOM events, not fetching on render (RTK Query's `refetchOnFocus` needs
 * its global listeners, which nothing else here uses).
 */
export function useRecheckOnReturn(): void {
  const { refetch } = useGetMyAccountQuery();
  useEffect(() => {
    const recheck = () => { if (document.visibilityState === "visible") void refetch(); };
    window.addEventListener("focus", recheck);
    document.addEventListener("visibilitychange", recheck);
    return () => {
      window.removeEventListener("focus", recheck);
      document.removeEventListener("visibilitychange", recheck);
    };
  }, [refetch]);
}
