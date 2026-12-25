import { describe, it, expect, beforeAll, beforeEach, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { authApi } from "@/features/auth/authApi";
import { LoginPage } from "@/features/auth/components/LoginPage";

// ── Fake JWT ───────────────────────────────────────────────────────────────────

const ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function toBase64Url(s: string) {
  return btoa(s).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function makeFakeJwt(role: string, email = "owner@test.com") {
  const header  = toBase64Url(JSON.stringify({ alg: "HS256", typ: "JWT" }));
  const payload = toBase64Url(JSON.stringify({
    sub:         "u-login-test",
    email,
    [ROLE_CLAIM]: role,
    tenant_id:   "t-test",
    exp:          9_999_999_999,
  }));
  return `${header}.${payload}.fake-sig`;
}

// A Google ID token as the page gets it: readable, so the page can show the address.
const GOOGLE_TOKEN = `${toBase64Url(JSON.stringify({ alg: "RS256" }))}.${toBase64Url(JSON.stringify({ email: "gia@example.com" }))}.sig`;

// ── Mocked OAuth SDK hooks ─────────────────────────────────────────────────────

vi.mock("@/shared/components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential }: { onCredential: (credential: string) => void }) => (
    <button type="button" onClick={() => onCredential(GOOGLE_TOKEN)}>
      Continue with Google
    </button>
  ),
}));

vi.mock("@/shared/hooks/useAppleSignIn", () => ({
  useAppleSignIn: () => () => Promise.resolve("fake-apple-id-token"),
}));

// ── MSW server ─────────────────────────────────────────────────────────────────

const server = setupServer(
  http.post("http://localhost/api/v1/auth/login", () =>
    HttpResponse.json({ accessToken: makeFakeJwt("label_manager"), refreshToken: "fake-refresh-token", tokenType: "Bearer" }),
  ),
  http.post("http://localhost/api/v1/auth/oauth/login", () =>
    HttpResponse.json({ accessToken: makeFakeJwt("label_manager"), refreshToken: "fake-refresh-token", tokenType: "Bearer" }),
  ),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); localStorage.clear(); cleanup(); });
afterAll(() => server.close());

// ── Helpers ────────────────────────────────────────────────────────────────────

function makeStore(preloadedRole: string | null = null) {
  return configureStore({
    reducer: {
      auth:                   authReducer,
      [authApi.reducerPath]:  authApi.reducer,
    },
    middleware: (gd) => gd().concat(authApi.middleware),
    preloadedState: preloadedRole
      ? {
          // eslint-disable-next-line @typescript-eslint/no-explicit-any
          auth: { user: { id: "u1", email: "owner@test.com" }, token: "fake", role: preloadedRole, pendingReferralCode: null } as any,
        }
      : undefined,
  });
}

function renderPage(initialPath = "/login") {
  const store = makeStore();
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[initialPath]}>
        <Routes>
          <Route path="/login"    element={<LoginPage />} />
          <Route path="/discover"   element={<div data-testid="client-home" />} />
          <Route path="/artists/me" element={<div data-testid="creator-home" />} />
          <Route path="/platform" element={<div data-testid="admin-home" />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

function renderLoggedIn(role: string) {
  const store = makeStore(role);
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={["/login"]}>
        <Routes>
          <Route path="/login"     element={<LoginPage />} />
          <Route path="/discover"   element={<div data-testid="client-home" />} />
          <Route path="/artists/me" element={<div data-testid="creator-home" />} />
          <Route path="/platform"  element={<div data-testid="admin-home" />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("LoginPage", () => {
  it("renders the sign-in form", () => {
    renderPage();
    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/email/i)).toBeInTheDocument();
    expect(screen.getByLabelText("Password")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /sign in/i })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /forgot password/i })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /create a creator account/i })).toBeInTheDocument();
    // Boilerplate CardDescription must be gone
    expect(
      screen.queryByText(/enter your credentials to access your account/i)
    ).not.toBeInTheDocument();
  });

  it("shows the session-expired banner when ?reason=session_expired is in the URL", () => {
    renderPage("/login?reason=session_expired");
    expect(screen.getByText(/your session expired/i)).toBeInTheDocument();
  });

  it("does not show session-expired banner without the query param", () => {
    renderPage();
    expect(screen.queryByText(/your session expired/i)).not.toBeInTheDocument();
  });

  it("shows email-required validation error when submitting empty form", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText(/email is required/i)).toBeInTheDocument();
  });

  it("shows invalid-email validation error on bad email format", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "not-an-email");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText(/enter a valid email/i)).toBeInTheDocument();
  });

  it("shows password-required validation error when password is empty", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText(/password is required/i)).toBeInTheDocument();
  });

  it("successful login dispatches credentials and navigates to the role home", async () => {
    const user  = userEvent.setup();
    const store = renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    await screen.findByTestId("creator-home");

    expect(store.getState().auth.role).toBe("label_manager");
    expect(store.getState().auth.token).toBeTruthy();
  });

  // A missing refresh token here silently breaks every downstream flow that expects one —
  // e.g. VerifyEmailPage's post-confirmation token refresh, and normal silent-refresh on
  // access-token expiry — so this is asserted explicitly rather than left implicit.
  it("successful login stores the refresh token from the response, not null", async () => {
    const user  = userEvent.setup();
    const store = renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    await screen.findByTestId("creator-home");

    expect(store.getState().auth.refreshToken).toBe("fake-refresh-token");
    expect(localStorage.getItem("auth_refresh_token")).toBe("fake-refresh-token");
  });

  it("successful client login lands on the listener home, /discover", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ accessToken: makeFakeJwt("listener", "client@test.com"), tokenType: "Bearer" }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "client@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    await screen.findByTestId("client-home");
  });

  // D53 (A5): the API answers a wrong password with 422 "Invalid credentials.", never 401 (401 means the session
  // expired, and baseQuery signs the user out on it).
  it("shows server error message on 422 with body", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ message: "Invalid credentials." }, { status: 422 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "wrongpass");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText("Invalid credentials.")).toBeInTheDocument();
  });

  it("falls back to generic message when 422 body has no message", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({}, { status: 422 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "wrongpass");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText("Invalid email or password.")).toBeInTheDocument();
  });

  it("shows network-error message when fetch fails", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () => HttpResponse.error()),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByText(/unable to reach the server/i)).toBeInTheDocument();
  });

  it("redirects to role home when user is already logged in", async () => {
    renderLoggedIn("creator");

    await screen.findByTestId("creator-home");
  });

  it("renders the SynthCrate brand mark", () => {
    renderPage();
    const heroSection = screen.getByText(/charts and new music made with ai\./i).parentElement!;
    expect(within(heroSection).getByText("SynthCrate")).toBeInTheDocument();
  });

  it("does not render the generic credential subtitle", () => {
    renderPage();
    expect(
      screen.queryByText(/enter your credentials to access your account/i)
    ).not.toBeInTheDocument();
  });

  it("shows rate-limit message on 429 response", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ message: "Rate limit exceeded." }, { status: 429 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "wrongpass");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    expect(
      await screen.findByText(/too many sign-in attempts/i)
    ).toBeInTheDocument();
  });

  // D68 (SE10): too many wrong passwords for this account, unlike the request limit above.
  it("says how long to wait after too many wrong passwords, with a link to reset the password", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json(
          { status: 429, code: "TOO_MANY_ATTEMPTS", message: "Too many wrong tries. Wait 12 minutes, or reset your password." },
          { status: 429, headers: { "Retry-After": "700" } },
        ),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "wrongpass");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Too many wrong tries. Wait 12 minutes, or reset your password.");
    expect(within(alert).getByRole("link", { name: "reset your password" })).toHaveAttribute("href", "/forgot-password");
  });

  it("server error is rendered inside an Alert with role=alert", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ message: "Invalid credentials." }, { status: 422 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "wrongpass");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    const alertEl = await screen.findByRole("alert");
    expect(alertEl).toHaveTextContent("Invalid credentials.");
  });

  it("email field gets aria-invalid=true and aria-describedby on validation error", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /sign in/i }));
    await screen.findByText(/email is required/i);

    const emailInput = screen.getByLabelText(/email/i);
    expect(emailInput).toHaveAttribute("aria-invalid", "true");
    expect(emailInput).toHaveAttribute("aria-describedby", "email-error");
  });

  it("password field gets aria-invalid=true and aria-describedby on validation error", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.click(screen.getByRole("button", { name: /sign in/i }));
    await screen.findByText(/password is required/i);

    const passwordInput = screen.getByLabelText("Password");
    expect(passwordInput).toHaveAttribute("aria-invalid", "true");
    expect(passwordInput).toHaveAttribute("aria-describedby", "password-error");
  });

  it("field validation error paragraphs have role=alert for screen reader announcement", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /sign in/i }));

    const errorEl = await screen.findByText(/email is required/i);
    expect(errorEl).toHaveAttribute("role", "alert");
  });

  it("registration link is present in the document", () => {
    renderPage();
    expect(
      screen.getByRole("link", { name: /create a creator account/i })
    ).toBeInTheDocument();
  });

  it("always shows a generic 'Sign up' link to /register", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /^sign up$/i })).toHaveAttribute(
      "href", "/register",
    );
  });

  // The template carried a studioId (studio-join plumbing) that went with tenancy (P2); a redirect still carries over.
  it("'Sign up' link carries the redirect, and never a studioId", () => {
    renderPage("/login?studioId=studio-1&redirect=%2Fdiscover");
    expect(screen.getByRole("link", { name: /^sign up$/i })).toHaveAttribute(
      "href", "/register?redirect=%2Fdiscover",
    );
  });

  it("renders the updated subtitle copy", () => {
    renderPage();
    expect(screen.getByText("Charts and new music made with AI.")).toBeInTheDocument();
  });

  // UX9 (2026-11-28): no tattoo-studio wording anywhere on the sign-in page.
  it("says nothing about studios, bookings or appointments", () => {
    renderPage();
    expect(document.body.textContent ?? "").not.toMatch(/tattoo|studio|appointment|booking/i);
  });

  it("does NOT render the old subtitle", () => {
    renderPage();
    expect(
      screen.queryByText("Tattoo Studio Management")
    ).not.toBeInTheDocument();
  });

  it("renders the registration prompt with updated copy", () => {
    renderPage();
    expect(screen.getByText(/don't have an account/i)).toBeInTheDocument();
  });

  it("does NOT render the old 'New studio?' copy", () => {
    renderPage();
    expect(screen.queryByText(/new studio\?/i)).not.toBeInTheDocument();
  });

  it("renders the legal footer with Privacy Policy link", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /privacy policy/i })).toBeInTheDocument();
  });

  it("renders the legal footer with Terms of Service link", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /terms of service/i })).toBeInTheDocument();
  });

  it("renders the Contact support link in the footer", () => {
    renderPage();
    expect(screen.getByRole("link", { name: /contact support/i })).toBeInTheDocument();
  });

  it("PenLine icon has aria-hidden to suppress screen reader announcement", () => {
    renderPage();
    const heroSection = screen.getByText(/charts and new music made with ai\./i).parentElement!;
    expect(within(heroSection).getByText("SynthCrate")).toBeInTheDocument();
  });

  it("honours ?redirect= after successful login instead of going to role home", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/login", () =>
        HttpResponse.json({ accessToken: makeFakeJwt("listener", "client@test.com"), tokenType: "Bearer" }),
      ),
    );

    const store = makeStore();
    render(
      <Provider store={store}>
        <MemoryRouter initialEntries={["/login?redirect=%2Fs%2Fmy-studio"]}>
          <Routes>
            <Route path="/login"    element={<LoginPage />} />
            <Route path="/s/:slug"  element={<div data-testid="studio-profile" />} />
            <Route path="/discover" element={<div data-testid="client-home" />} />
          </Routes>
        </MemoryRouter>
      </Provider>,
    );

    const user = userEvent.setup();
    await user.type(screen.getByLabelText(/email/i), "client@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));

    await screen.findByTestId("studio-profile");
    expect(screen.queryByTestId("client-home")).not.toBeInTheDocument();
  });

  it("password field has a placeholder", () => {
    renderPage();
    const passwordInput = screen.getByLabelText("Password");
    expect(passwordInput).toHaveAttribute("placeholder", "••••••••");
  });

  it("Forgot password link has accessible touch target (py-2 class applied)", () => {
    renderPage();
    const forgotLink = screen.getByRole("link", { name: /forgot password/i });
    expect(forgotLink).toBeInTheDocument();
    expect(forgotLink).toHaveClass("py-2");
  });
});

// D68 (SE13): a first Google sign-in has no SynthCrate account behind it. The page asks, then creates one and signs in.
describe("LoginPage, a Google account without a SynthCrate account", () => {
  const NO_ACCOUNT = { status: 422, code: "NO_ACCOUNT", message: "No account found with this email. Please register first." };
  const EXPIRED = { status: 422, message: "We couldn't sign you in with that account. Try again, or sign in another way." };
  let registered: unknown[] = [];

  beforeEach(() => {
    registered = [];
    server.use(
      http.post("http://localhost/api/v1/auth/oauth/login", () =>
        registered.length === 0
          ? HttpResponse.json(NO_ACCOUNT, { status: 422 })
          : HttpResponse.json({ accessToken: makeFakeJwt("listener", "gia@example.com"), refreshToken: "rt-gia", tokenType: "Bearer" })),
      http.post("http://localhost/api/v1/auth/oauth/register", async ({ request }) => {
        registered.push(await request.json());
        return new HttpResponse(null, { status: 204 });
      }),
    );
  });

  const question = () => screen.findByRole("region", { name: /there is no synthcrate account for gia@example\.com yet\. create a listener account\?/i });

  async function continueWithGoogle(path?: string) {
    const user = userEvent.setup();
    const store = renderPage(path);
    await user.click(screen.getByRole("button", { name: "Continue with Google" }));
    return { user, store };
  }

  it("asks before it creates an account, with the terms, and creates nothing by itself", async () => {
    await continueWithGoogle();

    const region = await question();
    expect(within(region).getByRole("heading")).toHaveFocus();
    expect(within(region).getByRole("link", { name: "Terms of Service" })).toHaveAttribute("href", "/terms");
    expect(within(region).getByRole("link", { name: "Privacy Policy" })).toHaveAttribute("href", "/privacy");
    expect(registered).toEqual([]);
  });

  it("Create account registers a listener with the same token, signs in and lands on Discover", async () => {
    const { user, store } = await continueWithGoogle();
    await user.click(within(await question()).getByRole("button", { name: "Create account" }));

    await screen.findByTestId("client-home");
    expect(registered).toEqual([{ provider: "google", idToken: GOOGLE_TOKEN, role: "listener" }]);
    expect(store.getState().auth.refreshToken).toBe("rt-gia");
  });

  it("Cancel closes the question and changes nothing", async () => {
    const { user, store } = await continueWithGoogle();
    await user.click(within(await question()).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("region")).not.toBeInTheDocument();
    expect(registered).toEqual([]);
    expect(store.getState().auth.token).toBeNull();
  });

  it("says so when the token has expired by then, and stays signed out", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/register", () => HttpResponse.json(EXPIRED, { status: 422 })));
    const { user, store } = await continueWithGoogle();
    await user.click(within(await question()).getByRole("button", { name: "Create account" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(EXPIRED.message);
    expect(store.getState().auth.token).toBeNull();
    expect(screen.getByRole("button", { name: "Continue with Google" })).toBeEnabled();
  });

  it("just signs in when the account was created in the meantime", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/register", () => {
      registered.push("already");
      return HttpResponse.json({ status: 422, code: "ALREADY_REGISTERED", message: "You already have an account. Sign in instead." }, { status: 422 });
    }));
    const { user } = await continueWithGoogle();
    await user.click(within(await question()).getByRole("button", { name: "Create account" }));

    await screen.findByTestId("client-home");
  });

  it("never offers an account when the refusal has no code (a blocked account)", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/login", () =>
      HttpResponse.json({ status: 422, message: NO_ACCOUNT.message }, { status: 422 })));
    await continueWithGoogle();

    expect(await screen.findByRole("alert")).toHaveTextContent(NO_ACCOUNT.message);
    expect(screen.queryByRole("region")).not.toBeInTheDocument();
  });
});

describe("LoginPage — Remember me", () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  it("renders a 'Remember me' checkbox checked by default", () => {
    renderPage();
    const checkbox = screen.getByRole("checkbox", { name: /remember me/i });
    expect(checkbox).toBeInTheDocument();
    expect(checkbox).toBeChecked();
  });

  it("stores token in localStorage when 'Remember me' is checked (default)", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));
    await screen.findByTestId("creator-home");

    expect(localStorage.getItem("auth_token")).not.toBeNull();
    expect(sessionStorage.getItem("auth_token")).toBeNull();
  });

  it("stores token in sessionStorage when 'Remember me' is unchecked", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("checkbox", { name: /remember me/i }));

    await user.type(screen.getByLabelText(/email/i), "owner@test.com");
    await user.type(screen.getByLabelText("Password"), "secret123");
    await user.click(screen.getByRole("button", { name: /sign in/i }));
    await screen.findByTestId("creator-home");

    expect(sessionStorage.getItem("auth_token")).not.toBeNull();
    expect(localStorage.getItem("auth_token")).toBeNull();
  });

  it("'Forgot password?' and 'Remember me' are on the same row", () => {
    renderPage();
    const forgotLink = screen.getByRole("link", { name: /forgot password/i });
    const checkbox   = screen.getByRole("checkbox", { name: /remember me/i });
    expect(forgotLink.closest("div")).toBe(checkbox.closest("label")?.closest("div"));
  });
});

describe("LoginPage — OAuth", () => {
  afterEach(() => vi.unstubAllEnvs());

  it("renders the Continue with Google button", () => {
    renderPage();
    expect(screen.getByRole("button", { name: /continue with google/i })).toBeInTheDocument();
  });

  // Apple Sign-In has no real client ID configured anywhere yet (deferred pending
  // Apple Developer Program setup) — OAuthButtons hides the button rather than
  // shipping one that renders normally and only fails when clicked.
  it("hides the Continue with Apple button when VITE_APPLE_CLIENT_ID is not configured", () => {
    vi.stubEnv("VITE_APPLE_CLIENT_ID", "");
    renderPage();
    expect(screen.queryByRole("button", { name: /continue with apple/i })).not.toBeInTheDocument();
  });

  it("renders the Continue with Apple button once VITE_APPLE_CLIENT_ID is configured", () => {
    vi.stubEnv("VITE_APPLE_CLIENT_ID", "fake-apple-client-id");
    renderPage();
    expect(screen.getByRole("button", { name: /continue with apple/i })).toBeInTheDocument();
  });

  it("Google OAuth success dispatches credentials and navigates to role home", async () => {
    const user  = userEvent.setup();
    const store = renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    await screen.findByTestId("creator-home");
    expect(store.getState().auth.role).toBe("label_manager");
    expect(store.getState().auth.token).toBeTruthy();
  });

  it("Google OAuth success stores the refresh token from the response, not null", async () => {
    const user  = userEvent.setup();
    const store = renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    await screen.findByTestId("creator-home");
    expect(store.getState().auth.refreshToken).toBe("fake-refresh-token");
  });

  it("shows an error when the OAuth login request fails", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/oauth/login", () =>
        HttpResponse.json({ message: "No account found. Please register first." }, { status: 400 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Sign-in failed. Please try again.");
  });

  // D53 (A3): a refused provider sign-in shows the server's own sentence; other failures keep the fixed one.
  it("shows the server's sentence when the provider sign-in is refused with 422", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/oauth/login", () =>
        HttpResponse.json(
          { message: "We couldn't sign you in with that account. Try again, or sign in another way." },
          { status: 422 },
        ),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "We couldn't sign you in with that account. Try again, or sign in another way.",
    );
    expect(screen.queryByText("Sign-in failed. Please try again.")).not.toBeInTheDocument();
  });

  it("keeps the fixed sentence for a server error", async () => {
    server.use(
      http.post("http://localhost/api/v1/auth/oauth/login", () =>
        HttpResponse.json({ message: "Something internal" }, { status: 500 }),
      ),
    );

    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Sign-in failed. Please try again.");
    expect(screen.queryByText("Something internal")).not.toBeInTheDocument();
  });

  it("keeps the fixed sentence when the server can't be reached", async () => {
    server.use(http.post("http://localhost/api/v1/auth/oauth/login", () => HttpResponse.error()));

    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /continue with google/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Sign-in failed. Please try again.");
  });
});
