import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

interface LoginRequest {
  email:    string;
  password: string;
}

export interface AuthResponse {
  accessToken:  string;
  refreshToken: string;
  tokenType:    string;
}

interface RegisterUserRequest {
  email:      string;
  password:   string;
  role:       string;
  firstName?: string;
}

/** Direct creator sign-up (P2): the account and its creator profile, in the creator role. */
interface RegisterCreatorRequest {
  email:     string;
  password:  string;
  firstName: string;
  lastName:  string;
}

interface OAuthLoginRequest {
  provider: string;
  idToken:  string;
}

interface OAuthRegisterRequest {
  provider: string;
  idToken:  string;
  role:     string;
}

interface ResetPasswordRequest {
  email:       string;
  token:       string;
  newPassword: string;
}

interface RefreshTokenRequest {
  refreshToken: string;
}

interface ChangePasswordRequest {
  currentPassword: string;
  newPassword:     string;
}

/**
 * Exactly one confirmation (D51): the current password for an account that has one; otherwise a fresh Google ID
 * token or the token of the emailed link.
 */
interface RequestChangeEmailRequest {
  currentPassword?:   string;
  googleIdToken?:     string;
  confirmationToken?: string;
  newEmail:           string;
}

export const authApi = createApi({
  reducerPath: "authApi",
  baseQuery,
  tagTypes: [],
  endpoints: (builder) => ({
    login: builder.mutation<AuthResponse, LoginRequest>({
      query: (body) => ({ url: "auth/login", method: "POST", body }),
    }),
    registerUser: builder.mutation<void, RegisterUserRequest>({
      query: (body) => ({ url: "auth/register", method: "POST", body }),
    }),
    registerCreator: builder.mutation<void, RegisterCreatorRequest>({
      query: (body) => ({ url: "auth/register/creator", method: "POST", body }),
    }),
    oauthLogin: builder.mutation<AuthResponse, OAuthLoginRequest>({
      query: (body) => ({ url: "auth/oauth/login", method: "POST", body }),
    }),
    oauthRegister: builder.mutation<void, OAuthRegisterRequest>({
      query: (body) => ({ url: "auth/oauth/register", method: "POST", body }),
    }),
    requestPasswordReset: builder.mutation<{ message: string }, string>({
      query: (email) => ({ url: "auth/forgot-password", method: "POST", body: { email } }),
    }),
    resetPassword: builder.mutation<void, ResetPasswordRequest>({
      query: (body) => ({ url: "auth/reset-password", method: "POST", body }),
    }),
    /** Ends the session this refresh token belongs to (D68). Used only by useSignOut. Sent even if the page closes. */
    signOut: builder.mutation<void, RefreshTokenRequest>({
      query: (body) => ({ url: "auth/logout", method: "POST", body, keepalive: true }),
    }),
    refreshToken: builder.mutation<AuthResponse, RefreshTokenRequest>({
      query: (body) => ({ url: "auth/refresh", method: "POST", body }),
    }),
    changePassword: builder.mutation<void, ChangePasswordRequest>({
      query: (body) => ({ url: "auth/change-password", method: "PATCH", body }),
    }),
    requestChangeEmail: builder.mutation<void, RequestChangeEmailRequest>({
      query: (body) => ({ url: "auth/change-email", method: "POST", body }),
    }),
    resendVerificationEmail: builder.mutation<void, void>({
      query: () => ({ url: "auth/resend-verification", method: "POST" }),
    }),
  }),
});

export const {
  useLoginMutation,
  useRegisterUserMutation,
  useRegisterCreatorMutation,
  useOauthLoginMutation,
  useOauthRegisterMutation,
  useRequestPasswordResetMutation,
  useResetPasswordMutation,
  useRefreshTokenMutation,
  useChangePasswordMutation,
  useRequestChangeEmailMutation,
  useResendVerificationEmailMutation,
} = authApi;
