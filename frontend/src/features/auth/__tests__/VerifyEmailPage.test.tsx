import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { accountApi } from "@/features/account/accountApi";
import authReducer, { TOKEN_KEY } from "@/features/auth/authSlice";
import { authApi } from "@/features/auth/authApi";
import { VerifyEmailPage } from "@/features/auth/components/VerifyEmailPage";

const ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function toBase64Url(s: string) {
  return btoa(s).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function makeFakeJwt(emailVerified: boolean) {
  const header  = toBase64Url(JSON.stringify({ alg: "HS256", typ: "JWT" }));
  const payload = toBase64Url(JSON.stringify({
    sub:            "u1",
    email:          "client@test.com",
    [ROLE_CLAIM]:   "listener",
    tenant_id:      "t-test",
    email_verified: emailVerified,
    exp:            9_999_999_999,
  }));
  return `${header}.${payload}.fake-sig`;
}

const server = setupServer();

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); localStorage.clear(); sessionStorage.clear(); cleanup(); });
afterAll(() => server.close());

function makeStore(preloaded?: { token: string; refreshToken: string | null }) {
  return configureStore({
    reducer: {
      auth:                  authReducer,
      [authApi.reducerPath]: authApi.reducer,
      [accountApi.reducerPath]: accountApi.reducer,
    },
    middleware: (gd) => gd().concat(authApi.middleware, accountApi.middleware),
    preloadedState: preloaded
      ? {
          auth: {
            user:                { id: "u1", email: "client@test.com", emailVerified: false },
            token:               preloaded.token,
            refreshToken:        preloaded.refreshToken,
            role:                "listener",
            pendingReferralCode: null,
            // eslint-disable-next-line @typescript-eslint/no-explicit-any
          } as any,
        }
      : undefined,
  });
}

function LoginProbe() {
  return <div data-testid="login-page">{useLocation().search}</div>;
}

function renderAt(path: string, store = makeStore()) {
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/verify-email" element={<VerifyEmailPage />} />
          <Route path="/login" element={<LoginProbe />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

describe("VerifyEmailPage", () => {
  it("shows success when the backend confirms the token", async () => {
    server.use(
      http.get("http://localhost/api/v1/auth/verify-email", () => new HttpResponse(null, { status: 204 })),
    );

    renderAt("/verify-email?userId=u1&token=abc");

    expect(await screen.findByText(/email confirmed!/i)).toBeInTheDocument();
  });

  it("shows an error when required query params are missing", async () => {
    renderAt("/verify-email");

    expect(await screen.findByText(/verification failed/i)).toBeInTheDocument();
  });

  it("shows an error when the backend rejects the token", async () => {
    server.use(
      http.get("http://localhost/api/v1/auth/verify-email", () =>
        HttpResponse.json({ message: "Invalid confirmation request." }, { status: 400 })),
    );

    renderAt("/verify-email?userId=u1&token=bad");

    expect(await screen.findByText(/verification failed/i)).toBeInTheDocument();
  });

  it("refreshes the session token when the user already has an active session", async () => {
    server.use(
      http.get("http://localhost/api/v1/auth/verify-email", () => new HttpResponse(null, { status: 204 })),
      http.post("http://localhost/api/v1/auth/refresh", () =>
        HttpResponse.json({
          accessToken:  makeFakeJwt(true),
          refreshToken: "new-refresh-token",
          tokenType:    "Bearer",
        })),
    );

    const store = makeStore({ token: "stale-token", refreshToken: "old-refresh-token" });
    renderAt("/verify-email?userId=u1&token=abc", store);

    await screen.findByText(/email confirmed!/i);

    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(store.getState().auth.user?.emailVerified).toBe(true);
    expect(store.getState().auth.refreshToken).toBe("new-refresh-token");
  });

  it("does not attempt a refresh when there is no active session", async () => {
    let refreshCalled = false;
    server.use(
      http.get("http://localhost/api/v1/auth/verify-email", () => new HttpResponse(null, { status: 204 })),
      http.post("http://localhost/api/v1/auth/refresh", () => {
        refreshCalled = true;
        return HttpResponse.json({ accessToken: makeFakeJwt(true), refreshToken: "x", tokenType: "Bearer" });
      }),
    );

    renderAt("/verify-email?userId=u1&token=abc");

    await screen.findByText(/email confirmed!/i);
    expect(refreshCalled).toBe(false);
  });

  // ── D68 (SE11, F9) ─────────────────────────────────────────────────────────

  const refused = http.get("http://localhost/api/v1/auth/verify-email", () =>
    HttpResponse.json({ message: "Invalid confirmation request." }, { status: 422 }));
  const account = (emailConfirmed: boolean) => http.get("http://localhost/api/v1/account/me", () =>
    HttpResponse.json({ email: "client@test.com", hasPassword: true, signInMethods: ["password"], emailConfirmed }));

  it("keeps a session meant for one browser window in that window", async () => {
    sessionStorage.setItem(TOKEN_KEY, "stale-token");
    server.use(
      http.get("http://localhost/api/v1/auth/verify-email", () => new HttpResponse(null, { status: 204 })),
      http.post("http://localhost/api/v1/auth/refresh", () =>
        HttpResponse.json({ accessToken: makeFakeJwt(true), refreshToken: "new-refresh-token", tokenType: "Bearer" })),
    );

    const store = makeStore({ token: "stale-token", refreshToken: "old-refresh-token" });
    renderAt("/verify-email?userId=u1&token=abc", store);

    await waitFor(() => { expect(store.getState().auth.refreshToken).toBe("new-refresh-token"); });
    expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
    expect(sessionStorage.getItem(TOKEN_KEY)).not.toBe("stale-token");
  });

  it("offers to send the link again when it failed and somebody is signed in", async () => {
    let asked = 0;
    server.use(refused, account(false),
      http.post("http://localhost/api/v1/auth/resend-verification", () => { asked += 1; return new HttpResponse(null, { status: 204 }); }));

    renderAt("/verify-email?userId=u1&token=old", makeStore({ token: makeFakeJwt(false), refreshToken: "r" }));

    await userEvent.click(await screen.findByRole("button", { name: "Send the link again" }));
    await waitFor(() => { expect(screen.getByRole("status")).toHaveTextContent("Sent."); });
    expect(asked).toBe(1);
  });

  it("sends somebody who isn't signed in to sign in first, and then to the Account page", async () => {
    server.use(refused);
    renderAt("/verify-email?userId=u1&token=old");

    await userEvent.click(await screen.findByRole("button", { name: "Sign in to get a new link" }));
    expect(screen.getByTestId("login-page")).toHaveTextContent("?redirect=%2Faccount");
    expect(screen.queryByRole("button", { name: "Send the link again" })).not.toBeInTheDocument();
  });

  it("says the email is confirmed when the same link is opened a second time", async () => {
    server.use(refused, account(true));
    renderAt("/verify-email?userId=u1&token=used", makeStore({ token: makeFakeJwt(false), refreshToken: "r" }));

    expect(await screen.findByText("Email confirmed!")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Continue" })).toBeInTheDocument();
    expect(screen.queryByText("Verification failed")).not.toBeInTheDocument();
  });
});
