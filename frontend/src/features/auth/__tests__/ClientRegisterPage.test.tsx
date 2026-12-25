import { describe, it, expect, beforeAll, beforeEach, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { toast } from "sonner";

import authReducer from "@/features/auth/authSlice";
import { authApi } from "@/features/auth/authApi";
import { ClientRegisterPage } from "@/features/auth/components/ClientRegisterPage";

vi.mock("sonner", () => ({ toast: { error: vi.fn(), success: vi.fn() } }));

vi.mock("@/shared/components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential }: { onCredential: (credential: string) => void }) => (
    <button type="button" onClick={() => onCredential("fake-google-id-token")}>
      Continue with Google
    </button>
  ),
}));

// ── Fake JWT ───────────────────────────────────────────────────────────────────

const ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function toBase64Url(s: string) {
  return btoa(s).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function makeFakeJwt(role = "listener") {
  const header  = toBase64Url(JSON.stringify({ alg: "HS256", typ: "JWT" }));
  const payload = toBase64Url(JSON.stringify({
    sub:          "u-client-test",
    email:        "new.client@example.com",
    [ROLE_CLAIM]: role,
    tenant_id:    "t-test",
    exp:          9_999_999_999,
  }));
  return `${header}.${payload}.fake-sig`;
}

// ── MSW server ─────────────────────────────────────────────────────────────────

const server = setupServer(
  http.post("http://localhost/api/v1/auth/register", () => new HttpResponse(null, { status: 204 })),
  http.post("http://localhost/api/v1/auth/login", () =>
    HttpResponse.json({ accessToken: makeFakeJwt(), refreshToken: "fake-refresh-token", tokenType: "Bearer" }),
  ),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); localStorage.clear(); sessionStorage.clear(); cleanup(); vi.clearAllMocks(); });
afterAll(() => server.close());

// ── Helpers ────────────────────────────────────────────────────────────────────

function makeStore(preloadedRole: string | null = null) {
  return configureStore({
    reducer: {
      auth:                  authReducer,
      [authApi.reducerPath]: authApi.reducer,
    },
    middleware: (gd) => gd().concat(authApi.middleware),
    preloadedState: preloadedRole
      ? {
          // eslint-disable-next-line @typescript-eslint/no-explicit-any
          auth: { user: { id: "u1", email: "x@test.com" }, token: "fake", role: preloadedRole, pendingReferralCode: null } as any,
        }
      : undefined,
  });
}

function renderPage(initialPath = "/client-register?studioId=studio-1") {
  const store = makeStore();
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route path="/client-register" element={<ClientRegisterPage />} />
          <Route path="/discover" element={<div data-testid="discover-page" />} />
          <Route path="/artist/:slug" element={<div data-testid="redirect-target" />} />
          <Route path="/login"    element={<div data-testid="login-page" />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/first name/i), "Alex");
  await user.type(screen.getByLabelText(/^email$/i), "new.client@example.com");
  await user.type(screen.getByLabelText(/^password$/i), "Password1!");
  await user.type(screen.getByLabelText(/confirm password/i), "Password1!");
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("ClientRegisterPage", () => {
  // UX9 (2026-11-28): the listener sign-up states its one concrete benefit and nothing about studios.
  it("says what a listener account is for, without tattoo-studio wording", () => {
    renderPage();
    expect(screen.getByText("Create a free listener account.")).toBeInTheDocument();
    expect(screen.getByText("Your plays count toward the charts while you're signed in.")).toBeInTheDocument();
    expect(document.body.textContent ?? "").not.toMatch(/tattoo|studio|appointment|booking/i);
  });

  it("shows the registration form even when studioId is missing (studio-less signup)", () => {
    renderPage("/client-register");
    expect(screen.getByRole("heading", { name: /create your account/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/first name/i)).toBeInTheDocument();
  });

  it("shows the registration form when studioId is present", () => {
    renderPage();
    expect(screen.getByRole("heading", { name: /create your account/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/first name/i)).toBeInTheDocument();
  });

  it("requires first name", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("button", { name: /create account/i }));
    expect(await screen.findByText(/first name is required/i)).toBeInTheDocument();
  });

  it("validates email format", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.type(screen.getByLabelText(/first name/i), "Alex");
    await user.type(screen.getByLabelText(/^email$/i), "not-an-email");
    await user.click(screen.getByRole("button", { name: /create account/i }));
    expect(await screen.findByText(/enter a valid email/i)).toBeInTheDocument();
  });

  it("requires password of at least 8 characters", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.type(screen.getByLabelText(/first name/i), "Alex");
    await user.type(screen.getByLabelText(/^email$/i), "a@example.com");
    await user.type(screen.getByLabelText(/^password$/i), "short");
    await user.click(screen.getByRole("button", { name: /create account/i }));
    const passwordInput = await screen.findByLabelText(/^password$/i);
    expect(passwordInput).toHaveAttribute("aria-describedby", "password-error");
    expect(document.getElementById("password-error")).toHaveTextContent(/at least 8 characters/i);
  });

  it("requires confirmPassword to match password", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.type(screen.getByLabelText(/first name/i), "Alex");
    await user.type(screen.getByLabelText(/^email$/i), "a@example.com");
    await user.type(screen.getByLabelText(/^password$/i), "Password1!");
    await user.type(screen.getByLabelText(/confirm password/i), "Different1!");
    await user.click(screen.getByRole("button", { name: /create account/i }));
    expect(await screen.findByText(/passwords do not match/i)).toBeInTheDocument();
  });

  it("registers, logs in, and navigates to redirectTo on success", async () => {
    const user = userEvent.setup();
    renderPage("/client-register?studioId=studio-1&redirect=%2Fartist%2Fmaria-silva");
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByTestId("redirect-target")).toBeInTheDocument();
  });

  // A missing refresh token here silently breaks VerifyEmailPage's post-confirmation
  // token refresh — the client's very first session after signup would otherwise
  // never be able to pick up the "email verified" claim without a full re-login.
  it("stores the refresh token from the auto-login response, not null", async () => {
    const user  = userEvent.setup();
    const store = renderPage("/client-register?studioId=studio-1&redirect=%2Fartist%2Fmaria-silva");
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    await screen.findByTestId("redirect-target");
    expect(store.getState().auth.refreshToken).toBe("fake-refresh-token");
    expect(localStorage.getItem("auth_refresh_token")).toBe("fake-refresh-token");
  });

  it("shows 'already exists' error on 409 and does not attempt login", async () => {
    let loginCalled = false;
    server.use(
      http.post("http://localhost/api/v1/auth/register", () =>
        HttpResponse.json({ message: "An account with this email already exists." }, { status: 409 }),
      ),
      http.post("http://localhost/api/v1/auth/login", () => {
        loginCalled = true;
        return HttpResponse.json({ accessToken: makeFakeJwt(), tokenType: "Bearer" });
      }),
    );

    const user = userEvent.setup();
    renderPage();
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByText(/already exists/i)).toBeInTheDocument();
    expect(loginCalled).toBe(false);
  });

  it("shows rate-limit message on 429", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/register", () => new HttpResponse(null, { status: 429 })),
    );

    const user = userEvent.setup();
    renderPage();
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByText(/too many attempts/i)).toBeInTheDocument();
  });

  it("shows a toast and redirects to /login when register succeeds but login fails", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ message: "Invalid credentials." }, { status: 401 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByTestId("login-page")).toBeInTheDocument();
    expect(toast.error).toHaveBeenCalledWith("Account created. Please sign in manually.");
  });

  it("redirects away when already authenticated", () => {
    const store = makeStore("listener");
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/client-register?studioId=studio-1"]}>
          <Routes>
            <Route path="/client-register" element={<ClientRegisterPage />} />
            <Route path="/discover" element={<div data-testid="client-home" />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );
    // An already-signed-in listener goes to their home, Discover.
    expect(screen.getByTestId("client-home")).toBeInTheDocument();
  });

  it("'Already have an account' link points to /login", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /sign in/i })).toHaveAttribute("href", "/login");
  });

  it("omits studioId from the register payload when signing up with no studio", async () => {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    let capturedBody: any = null;
    server.use(
      http.post("http://localhost/api/v1/auth/register", async ({ request }) => {
        capturedBody = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );

    const user = userEvent.setup();
    renderPage("/client-register");
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    await waitFor(() => expect(capturedBody).not.toBeNull());
    expect(capturedBody).not.toHaveProperty("studioId");
  });

  it("redirects to /discover by default when signing up with no studio", async () => {
    const user = userEvent.setup();
    renderPage("/client-register");
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByTestId("discover-page")).toBeInTheDocument();
  });

  it("redirects to /discover by default even when signing up with a studio (booking is gone)", async () => {
    const user = userEvent.setup();
    renderPage("/client-register?studioId=studio-1");
    await fillValidForm(user);
    await user.click(screen.getByRole("button", { name: /create account/i }));

    expect(await screen.findByTestId("discover-page")).toBeInTheDocument();
  });

  it("'Already have an account' keeps an explicit redirect for after sign-in", () => {
    renderPage("/client-register?redirect=%2Fartist%2Fmaria-silva");
    expect(screen.getByRole("link", { name: /sign in/i })).toHaveAttribute("href", "/login?redirect=%2Fartist%2Fmaria-silva");
  });
});

// D68 (SE13): the button on the sign-up page is the request itself, so nothing is asked first.
describe("ClientRegisterPage, sign-up with Google", () => {
  let calls: string[] = [];

  beforeEach(() => {
    calls = [];
    server.use(
      http.post("http://localhost/api/v1/auth/oauth/register", async ({ request }) => {
        const body = (await request.json()) as { role: string; idToken: string };
        calls.push(`register ${body.role} ${body.idToken}`);
        return new HttpResponse(null, { status: 204 });
      }),
      http.post("http://localhost/api/v1/auth/oauth/login", async ({ request }) => {
        const body = (await request.json()) as { idToken: string };
        calls.push(`login ${body.idToken}`);
        return HttpResponse.json({ accessToken: makeFakeJwt(), refreshToken: "rt-gia", tokenType: "Bearer" });
      }),
    );
  });

  async function continueWithGoogle(path: string) {
    const user = userEvent.setup();
    const store = renderPage(path);
    await user.click(screen.getByRole("button", { name: "Continue with Google" }));
    return store;
  }

  it("creates a listener, signs in with the same token and lands on Discover", async () => {
    const store = await continueWithGoogle("/client-register");

    await screen.findByTestId("discover-page");
    expect(calls).toEqual(["register listener fake-google-id-token", "login fake-google-id-token"]);
    expect(store.getState().auth.refreshToken).toBe("rt-gia");
  });

  it("keeps ?redirect=", async () => {
    await continueWithGoogle("/client-register?redirect=%2Fartist%2Fmaria-silva");
    await screen.findByTestId("redirect-target");
  });

  it("ignores a ?redirect= to another site", async () => {
    await continueWithGoogle("/client-register?redirect=%2F%2Fevil.example%2Fx");
    await screen.findByTestId("discover-page");
  });

  it("just signs in when the account exists already", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/register", () =>
      HttpResponse.json({ status: 422, code: "ALREADY_REGISTERED", message: "You already have an account. Sign in instead." }, { status: 422 })));
    await continueWithGoogle("/client-register");

    await screen.findByTestId("discover-page");
    expect(calls).toEqual(["login fake-google-id-token"]);
  });

  it("shows the server's sentence for an expired token and creates nothing", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/register", () =>
      HttpResponse.json({ status: 422, message: "We couldn't sign you in with that account. Try again, or sign in another way." }, { status: 422 })));
    const store = await continueWithGoogle("/client-register");

    expect(await screen.findByRole("alert")).toHaveTextContent(/couldn't sign you in with that account/i);
    expect(calls).toEqual([]);
    expect(store.getState().auth.token).toBeNull();
  });
});
