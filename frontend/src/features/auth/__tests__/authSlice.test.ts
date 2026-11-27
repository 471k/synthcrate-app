import { describe, it, expect, beforeEach, afterEach, vi } from "vitest";

// ── JWT helper ─────────────────────────────────────────────────────────────────
// Matches the structure that the real backend and fake-jwt.mjs produce.

const ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function toBase64Url(s: string) {
  return btoa(s).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function makeToken(claims: Record<string, unknown>): string {
  const header  = toBase64Url(JSON.stringify({ alg: "HS256", typ: "JWT" }));
  const payload = toBase64Url(JSON.stringify(claims));
  return `${header}.${payload}.fakesig`;
}

const EXP_FUTURE = Math.floor(Date.now() / 1000) + 3_600;
const EXP_PAST   = Math.floor(Date.now() / 1000) - 3_600;

const VALID_CLAIMS = {
  sub:          "user-0001",
  email:        "owner@test.com",
  tenant_id:    "studio-0001",
  [ROLE_CLAIM]: "label_manager",
  exp:          EXP_FUTURE,
};

// ── Helper: build a fresh store with a pre-seeded localStorage ─────────────────
// vi.resetModules() + dynamic import forces loadInitialState to re-run with the
// current localStorage contents — the only reliable way to test boot-time logic.

async function makeStore(token: string | null) {
  vi.resetModules();
  localStorage.clear();
  if (token !== null) localStorage.setItem("auth_token", token);

  const [{ default: authReducer }, { configureStore }] = await Promise.all([
    import("@/features/auth/authSlice"),
    import("@reduxjs/toolkit"),
  ]);
  return configureStore({ reducer: { auth: authReducer } });
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("authSlice — loadInitialState (token bootstrap)", () => {
  afterEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
  });

  // ── No token ─────────────────────────────────────────────────────────────────

  it("no token in localStorage → EMPTY state", async () => {
    const store = await makeStore(null);
    const s = store.getState().auth;
    expect(s.user).toBeNull();
    expect(s.token).toBeNull();
    expect(s.role).toBeNull();
  });

  // ── Happy path ────────────────────────────────────────────────────────────────

  it("valid non-expired token → hydrates user and role (and no tenant: P2)", async () => {
    const token = makeToken(VALID_CLAIMS);
    const store = await makeStore(token);
    const s = store.getState().auth;
    expect(s.user?.email).toBe("owner@test.com");
    expect(s.role).toBe("label_manager");
    expect(s).not.toHaveProperty("tenantId");
    expect(s.token).toBe(token);
  });

  // ── Expired token ─────────────────────────────────────────────────────────────

  it("expired token without a refresh token → EMPTY state", async () => {
    const store = await makeStore(makeToken({ ...VALID_CLAIMS, exp: EXP_PAST }));
    const s = store.getState().auth;
    expect(s.user).toBeNull();
    expect(s.token).toBeNull();
  });

  it("expired token without a refresh token → removed from localStorage", async () => {
    await makeStore(makeToken({ ...VALID_CLAIMS, exp: EXP_PAST }));
    expect(localStorage.getItem("auth_token")).toBeNull();
  });

  it("expired token WITH a refresh token → session kept for baseQuery to renew", async () => {
    const token = makeToken({ ...VALID_CLAIMS, exp: EXP_PAST });
    vi.resetModules();
    localStorage.clear();
    localStorage.setItem("auth_token", token);
    localStorage.setItem("auth_refresh_token", "user-0001.refresh");
    const [{ default: authReducer }, { configureStore }] = await Promise.all([
      import("@/features/auth/authSlice"),
      import("@reduxjs/toolkit"),
    ]);
    const s = configureStore({ reducer: { auth: authReducer } }).getState().auth;

    expect(s.role).toBe("label_manager");
    expect(s.token).toBe(token);
    expect(s.refreshToken).toBe("user-0001.refresh");
    expect(localStorage.getItem("auth_refresh_token")).toBe("user-0001.refresh");
  });

  // ── No-exp token ──────────────────────────────────────────────────────────────

  it("token without exp claim → treated as non-expiring, state hydrated", async () => {
    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    const { exp, ...withoutExp } = VALID_CLAIMS;
    const store = await makeStore(makeToken(withoutExp));
    expect(store.getState().auth.role).toBe("label_manager");
  });

  // ── Malformed / corrupted token ────────────────────────────────────────────────

  it("malformed token string → EMPTY state (parse error caught)", async () => {
    const store = await makeStore("not.a.jwt");
    expect(store.getState().auth.user).toBeNull();
  });

  it("token with unparseable payload → EMPTY state", async () => {
    const store = await makeStore("header.!!!.sig");
    expect(store.getState().auth.user).toBeNull();
  });

  // ── Role normalisation (exercised via loadInitialState) ────────────────────────

  it("unknown role in token → falls back to 'listener'", async () => {
    const store = await makeStore(
      makeToken({ ...VALID_CLAIMS, [ROLE_CLAIM]: "superadmin" })
    );
    expect(store.getState().auth.role).toBe("listener");
  });

  it("missing role claim → falls back to 'listener'", async () => {
    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    const { [ROLE_CLAIM]: _, ...withoutRole } = VALID_CLAIMS;
    const store = await makeStore(makeToken(withoutRole));
    expect(store.getState().auth.role).toBe("listener");
  });
});

// ── Reducer tests ──────────────────────────────────────────────────────────────

describe("authSlice — reducers", () => {
  beforeEach(() => {
    vi.resetModules();
    localStorage.clear();
  });
  afterEach(() => localStorage.clear());

  it("setCredentials stores token in localStorage and updates state", async () => {
    const { default: authReducer, setCredentials } = await import("@/features/auth/authSlice");
    const { configureStore } = await import("@reduxjs/toolkit");
    const store = configureStore({ reducer: { auth: authReducer } });

    const token = makeToken(VALID_CLAIMS);
    store.dispatch(setCredentials({
      user:     { id: "user-0001", email: "owner@test.com" },
      token,
      role:     "label_manager",
    }));

    const s = store.getState().auth;
    expect(s.token).toBe(token);
    expect(s.role).toBe("label_manager");
    expect(localStorage.getItem("auth_token")).toBe(token);
  });

  it("logout clears state and removes token from localStorage", async () => {
    const token = makeToken(VALID_CLAIMS);
    localStorage.setItem("auth_token", token);
    const { default: authReducer, logout } = await import("@/features/auth/authSlice");
    const { configureStore } = await import("@reduxjs/toolkit");
    const store = configureStore({ reducer: { auth: authReducer } });

    store.dispatch(logout());

    expect(store.getState().auth.user).toBeNull();
    expect(store.getState().auth.token).toBeNull();
    expect(localStorage.getItem("auth_token")).toBeNull();
  });

  it("setPendingReferralCode stores and clears the code", async () => {
    const { default: authReducer, setPendingReferralCode } = await import("@/features/auth/authSlice");
    const { configureStore } = await import("@reduxjs/toolkit");
    const store = configureStore({ reducer: { auth: authReducer } });

    store.dispatch(setPendingReferralCode("REF-123"));
    expect(store.getState().auth.pendingReferralCode).toBe("REF-123");

    store.dispatch(setPendingReferralCode(null));
    expect(store.getState().auth.pendingReferralCode).toBeNull();
  });
});

// ── Support Impersonation ───────────────────────────────────────────────────────
