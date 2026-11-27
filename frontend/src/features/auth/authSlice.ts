import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { decodeToken } from "@/shared/utils/jwt";
import type { AuthPayload, Role, User } from "@/shared/types/roles";

export const TOKEN_KEY  = "auth_token";
const REFRESH_TOKEN_KEY = "auth_refresh_token";


interface AuthState {
  user:                User | null;
  token:               string | null;
  refreshToken:        string | null;
  role:                Role | null;
  pendingReferralCode: string | null;
}

const EMPTY: AuthState = {
  user: null, token: null, refreshToken: null,
  role: null, pendingReferralCode: null,
};

// The tokens as persisted right now — another tab may have renewed them since this tab loaded.
// `remember` is where sign-in put them: localStorage ("remember me") or sessionStorage.
export function readStoredSession(): { token: string | null; refreshToken: string | null; remember: boolean } {
  try {
    const remember = localStorage.getItem(TOKEN_KEY) !== null;
    const storage  = remember ? localStorage : sessionStorage;
    return { token: storage.getItem(TOKEN_KEY), refreshToken: storage.getItem(REFRESH_TOKEN_KEY), remember };
  } catch {
    return { token: null, refreshToken: null, remember: true };
  }
}

function loadInitialState(): AuthState {
  try {
    const token        = localStorage.getItem(TOKEN_KEY) ?? sessionStorage.getItem(TOKEN_KEY);
    const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY) ?? sessionStorage.getItem(REFRESH_TOKEN_KEY);
    if (!token) return EMPTY;

    const payload = decodeToken(token);
    // The 15-minute access token has usually expired when someone comes back to the app or opens
    // a link from an email. With a refresh token the session is kept: baseQuery renews it before
    // the first request. Without one it ends.
    if (payload.exp && Date.now() / 1000 > payload.exp && !refreshToken) {
      localStorage.removeItem(TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      sessionStorage.removeItem(TOKEN_KEY);
      sessionStorage.removeItem(REFRESH_TOKEN_KEY);
      return EMPTY;
    }

    return {
      user: payload.user, token, refreshToken,
      role: payload.role,
      pendingReferralCode: null,
    };
  } catch {
    return EMPTY;
  }
}

const authSlice = createSlice({
  name: "auth",
  initialState: loadInitialState,
  reducers: {
    setCredentials: (state, { payload }: PayloadAction<AuthPayload & { remember?: boolean }>) => {
      state.user         = payload.user;
      state.token        = payload.token;
      state.refreshToken = payload.refreshToken ?? null;
      state.role         = payload.role;

      const storage = payload.remember !== false ? localStorage : sessionStorage;
      storage.setItem(TOKEN_KEY, payload.token);
      if (payload.refreshToken) {
        storage.setItem(REFRESH_TOKEN_KEY, payload.refreshToken);
      }
    },
    setPendingReferralCode: (state, { payload }: PayloadAction<string | null>) => {
      state.pendingReferralCode = payload;
    },
    logout: () => {
      localStorage.removeItem(TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      sessionStorage.removeItem(TOKEN_KEY);
      sessionStorage.removeItem(REFRESH_TOKEN_KEY);
      return EMPTY;
    },
  },
});

export const {
  setCredentials, setPendingReferralCode, logout,
} = authSlice.actions;
export default authSlice.reducer;
