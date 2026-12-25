import { useCallback } from "react";
import type { AppDispatch, RootState } from "@/app/store";
import { useAppDispatch } from "@/app/hooks";
import { authApi } from "./authApi";
import { logout } from "./authSlice";

/**
 * Signs this device out: the browser forgets its tokens at once, and the server is told to end the session (D68, SE5).
 * Nobody waits for that answer, so signing out also works offline; the session then ends by itself after 30 days.
 * The tokens go first: a request sent while they are still there would renew an expired session just to end it.
 */
function signOut() {
  return (dispatch: AppDispatch, getState: () => RootState): void => {
    const { refreshToken } = getState().auth;
    dispatch(logout());
    if (refreshToken) void dispatch(authApi.endpoints.signOut.initiate({ refreshToken }));
  };
}

/** Every "Log out" and "Sign out" button uses this. A session the server has already ended uses plain `logout()`. */
export function useSignOut(): () => void {
  const dispatch = useAppDispatch();
  return useCallback(() => { dispatch(signOut()); }, [dispatch]);
}
