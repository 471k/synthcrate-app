import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { logout, setCredentials } from "@/features/auth/authSlice";

interface UiState {
  readOnlyError:   string | null;
  sessionExpired:  boolean;
  planLimitError:  string | null;
}

const uiSlice = createSlice({
  name: "ui",
  initialState: {
    readOnlyError:   null,
    sessionExpired:  false,
    planLimitError:  null,
  } as UiState,
  reducers: {
    setReadOnlyError: (state, { payload }: PayloadAction<string>) => {
      state.readOnlyError = payload;
    },
    clearReadOnlyError: (state) => {
      state.readOnlyError = null;
    },
    setSessionExpired: (state) => {
      state.sessionExpired = true;
    },
    clearSessionExpired: (state) => {
      state.sessionExpired = false;
    },
    setPlanLimitError: (state, { payload }: PayloadAction<string>) => {
      state.planLimitError = payload;
    },
    clearPlanLimitError: (state) => {
      state.planLimitError = null;
    },
  },
  extraReducers: (builder) => {
    builder.addCase(logout, (state) => {
      state.readOnlyError   = null;
      state.sessionExpired  = false;
      state.planLimitError  = null;
    });
    // A late 401 on the sign-in page must not end the session that starts there.
    builder.addCase(setCredentials, (state) => {
      state.sessionExpired = false;
    });
  },
});

export const {
  setReadOnlyError, clearReadOnlyError,
  setSessionExpired, clearSessionExpired,
  setPlanLimitError, clearPlanLimitError,
} = uiSlice.actions;

export default uiSlice.reducer;
