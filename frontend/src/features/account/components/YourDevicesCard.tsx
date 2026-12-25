import { Loader2, MonitorSmartphone } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useSignOut } from "@/features/auth/useSignOut";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter,
  AlertDialogHeader, AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { Badge } from "@/shared/components/ui/badge";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { formatRelativeTimeFromNow } from "@/shared/utils/formatRelativeTime";
import {
  useEndMyOtherSessionsMutation, useEndMySessionMutation, useGetMySessionsQuery, type MySession,
} from "../accountApi";

const UNKNOWN_DEVICE = "Unknown device";
const FAILED = "That didn't work. Check your connection and try again.";

function DeviceRow({ session, busy, onSignOut }: { session: MySession; busy: boolean; onSignOut: () => void }) {
  const name = session.device ?? UNKNOWN_DEVICE;
  const lastUsed = session.isCurrent ? "In use now" : `Last used ${formatRelativeTimeFromNow(session.lastUsedAt)}`;
  return (
    <li className="flex items-center gap-3 py-2">
      <MonitorSmartphone className="h-4 w-4 text-muted-foreground shrink-0" aria-hidden="true" />
      <div className="flex-1 min-w-0">
        <div className="text-sm font-medium break-words">
          {name} {session.isCurrent && <Badge variant="secondary">This device</Badge>}
        </div>
        <p className="text-xs text-muted-foreground">
          {lastUsed}. Signed in on {new Date(session.signedInAt).toLocaleDateString()}.
        </p>
      </div>
      <Button
        type="button"
        variant="outline"
        className="min-h-11 shrink-0"
        disabled={busy}
        aria-label={`Sign out ${session.isCurrent ? "this device" : name}, ${lastUsed.toLowerCase()}`}
        onClick={onSignOut}
      >
        Sign out
      </Button>
    </li>
  );
}

/**
 * D68 (SE6): the devices signed in to this account, this one first. Any of them can be signed out here, or all the
 * others at once. A device shows its browser and system and when it was used: no address and no place.
 */
export function YourDevicesCard() {
  const { data: sessions, isLoading, isError, refetch } = useGetMySessionsQuery();
  const [endSession, endState] = useEndMySessionMutation();
  const [endOthers, endOthersState] = useEndMyOtherSessionsMutation();
  const [confirming, setConfirming] = useState(false);
  const [announcement, setAnnouncement] = useState("");
  const [failed, setFailed] = useState(false);
  const signOut = useSignOut();
  const navigate = useNavigate();

  const busy = endState.isLoading || endOthersState.isLoading;
  const others = sessions?.filter((s) => !s.isCurrent) ?? [];

  async function finish(request: Promise<{ error?: unknown }>, done: string) {
    setAnnouncement("");
    setFailed(false);
    const { error } = await request;
    if (error === undefined) setAnnouncement(done);
    else setFailed(true);
  }

  function signOutOf(session: MySession) {
    if (session.isCurrent) {
      signOut();
      void navigate("/login", { replace: true });
      return;
    }
    void finish(endSession(session.id), `${session.device ?? UNKNOWN_DEVICE} was signed out.`);
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-base">Your devices</CardTitle>
      </CardHeader>
      <CardContent className="space-y-3">
        {isLoading && (
          <div role="status" className="flex items-center gap-2 text-sm text-muted-foreground py-2">
            <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />
            Loading your devices
          </div>
        )}
        {isError && (
          <>
            <p className="text-sm text-destructive-text" role="alert">
              We couldn&apos;t load your devices. Check your connection and try again.
            </p>
            <Button type="button" variant="outline" className="min-h-11" onClick={() => void refetch()}>
              Try again
            </Button>
          </>
        )}
        {sessions && (
          <>
            <ul className="divide-y">
              {sessions.map((s) => (
                <DeviceRow key={s.id} session={s} busy={busy} onSignOut={() => { signOutOf(s); }} />
              ))}
            </ul>
            {others.length === 0 ? (
              <p className="text-sm text-muted-foreground">You&apos;re signed in only on this device.</p>
            ) : (
              <Button type="button" variant="outline" className="min-h-11" disabled={busy} onClick={() => { setConfirming(true); }}>
                Sign out everywhere else
              </Button>
            )}
          </>
        )}
        {failed && <p className="text-sm text-destructive-text" role="alert">{FAILED}</p>}
        <LiveAnnouncement message={announcement} />
      </CardContent>

      <AlertDialog open={confirming} onOpenChange={setConfirming}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Sign out everywhere else?</AlertDialogTitle>
            <AlertDialogDescription>
              Every other device is signed out at once and has to sign in again. You stay signed in here.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => void finish(endOthers(), "Your other devices were signed out.")}>
              Sign out everywhere else
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}
