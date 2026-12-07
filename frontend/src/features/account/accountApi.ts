import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

/** The account actions a confirmation is scoped to (D51): the wire names of POST /account/reauth/nonce and /action-links. */
export type AccountAction = "delete-account" | "change-email" | "set-password";

/** How an account signs in. Never the provider's own account id. */
export type SignInMethod = "password" | "google" | "apple";

/** GET /api/v1/account/me: the caller's own account. */
export interface MyAccount {
  email: string;
  hasPassword: boolean;
  signInMethods: SignInMethod[];
}

/**
 * What an account without a password confirms an action with (D51): a fresh Google ID token, or the token of the
 * link we emailed. Exactly one is sent.
 */
export type PasswordlessProof = { googleIdToken: string } | { confirmationToken: string };

/**
 * Deleting your own account re-confirms it's you (POST /api/v1/account/delete) with exactly one of: your password,
 * or, for an account without one, a Google re-sign-in or the emailed link.
 */
export type DeleteMyAccountRequest = { password: string } | PasswordlessProof;

export interface ReauthNonce {
  nonce: string;
  expiresAt: string;
}

export type SetPasswordRequest = { newPassword: string } & PasswordlessProof;

export const accountApi = createApi({
  reducerPath: "accountApi",
  baseQuery,
  tagTypes: ["MyAccount"],
  endpoints: (builder) => ({
    getMyAccount: builder.query<MyAccount, void>({
      query: () => "account/me",
      providesTags: ["MyAccount"],
    }),
    deleteMyAccount: builder.mutation<void, DeleteMyAccountRequest>({
      query: (body) => ({ url: "account/delete", method: "POST", body }),
    }),
    /** A nonce to start Google with: 5 minutes, one use, for this action only. */
    issueReauthNonce: builder.mutation<ReauthNonce, AccountAction>({
      query: (action) => ({ url: "account/reauth/nonce", method: "POST", body: { action } }),
    }),
    /** Always 202: the answer doesn't say whether mail went out. At most 3 an hour (then 429). */
    requestAccountActionLink: builder.mutation<void, AccountAction>({
      query: (action) => ({ url: "account/action-links", method: "POST", body: { action } }),
    }),
    setPassword: builder.mutation<void, SetPasswordRequest>({
      query: (body) => ({ url: "account/set-password", method: "POST", body }),
      invalidatesTags: ["MyAccount"],
    }),
  }),
});

export const {
  useGetMyAccountQuery,
  useDeleteMyAccountMutation,
  useIssueReauthNonceMutation,
  useRequestAccountActionLinkMutation,
  useSetPasswordMutation,
} = accountApi;
