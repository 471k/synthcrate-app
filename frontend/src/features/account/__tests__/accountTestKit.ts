import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";

import authReducer from "@/features/auth/authSlice";
import { authApi } from "@/features/auth/authApi";
import { accountApi, type MyAccount } from "@/features/account/accountApi";

/** Shared by the account pages' tests (D51): the accounts GET account/me can describe, and a store with both APIs. */
export const API = "http://localhost/api/v1";

export const PASSWORD_ACCOUNT: MyAccount = { email: "lena@example.com", hasPassword: true, signInMethods: ["password"], emailConfirmed: true };
export const GOOGLE_ACCOUNT: MyAccount = { email: "lena@example.com", hasPassword: false, signInMethods: ["google"], emailConfirmed: true };
export const APPLE_ACCOUNT: MyAccount = { email: "lena@example.com", hasPassword: false, signInMethods: ["apple"], emailConfirmed: true };
/** Created before sign-in methods were recorded: no password, and no method listed yet. */
export const UNRECORDED_ACCOUNT: MyAccount = { email: "lena@example.com", hasPassword: false, signInMethods: [], emailConfirmed: true };

export const GENERIC_FAILURE = "We couldn't confirm it's you. Try again.";

export function myAccount(account: MyAccount) {
  return http.get(`${API}/account/me`, () => HttpResponse.json(account));
}

/** GET account/sessions with this browser only (D68). */
export function onlyThisDevice() {
  const now = new Date().toISOString();
  return http.get(`${API}/account/sessions`, () =>
    HttpResponse.json([{ id: "s-here", device: "Firefox on Windows", signedInAt: now, lastUsedAt: now, isCurrent: true }]));
}

export function refusal(status: number, message: string) {
  return HttpResponse.json({ status, message }, { status });
}

export function makeAccountStore() {
  return configureStore({
    reducer: {
      auth: authReducer,
      [accountApi.reducerPath]: accountApi.reducer,
      [authApi.reducerPath]: authApi.reducer,
    },
    middleware: (gd) => gd().concat(accountApi.middleware, authApi.middleware),
  });
}
