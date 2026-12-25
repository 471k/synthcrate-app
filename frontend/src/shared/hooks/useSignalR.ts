import { useEffect } from "react";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { renewExpiredSession } from "@/shared/api/baseQuery";
import { createHubConnection } from "@/shared/signalr/createHubConnection";
import { hubBaseUrl } from "@/shared/signalr/hubBaseUrl";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { incrementUnreadIfVisible } from "@/features/notifications/incrementUnreadIfVisible";
import type { NotificationLogResponse } from "@/features/notifications/notification.types";
import { isTokenExpired } from "@/shared/utils/jwt";

// The template also listened on the schedule and design hubs for appointment, deposit, payment and design
// events; those went with the tattoo domain in the extraction (2026-11-25). It also joined the caller's studio
// group (JoinStudio, checked against the tenant claim); since P2 the server adds every connection to its own
// user's group on connect, so there is nothing to join.
export function useSignalR() {
  const token    = useAppSelector((s) => s.auth.token);
  const dispatch = useAppDispatch();

  useEffect(() => {
    if (!token || isTokenExpired(token)) return;

    // Direct to the local backend only for a dev browser on this machine; relative otherwise (see hubBaseUrl).
    const notifConn = createHubConnection(`${hubBaseUrl()}/hubs/notification`, token, () => { void dispatch(renewExpiredSession()); });

    // Handlers must have a block body: a single-expression arrow returns dispatch's value, which SignalR's
    // client tries to send back as an invocation result and which can drop the next message.
    notifConn.on("NotificationReceived", (pushed?: NotificationLogResponse) => {
      dispatch(notificationsApi.util.invalidateTags(["NotificationLog"]));
      void incrementUnreadIfVisible(dispatch, pushed);
    });

    const notifStart = notifConn.start().catch(() => {});

    return () => {
      // Wait for the start handshake to settle before stopping — calling stop()
      // mid-negotiation makes SignalR log a spurious error on StrictMode remounts.
      void notifStart.finally(() => notifConn.stop());
    };
  }, [token, dispatch]);
}
