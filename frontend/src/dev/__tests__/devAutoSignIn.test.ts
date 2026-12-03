import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { configureStore } from "@reduxjs/toolkit";
import authReducer from "@/features/auth/authSlice";
import { DEV_MODE_KEY, devAutoSignIn, readDevMode, switchDevMode } from "../devAutoSignIn";

// One expiry for the whole file: computed per call, the expected token and the one the fetch returned could straddle
// a second boundary and differ (a flake seen in D29's full run).
const EXP = Math.floor(Date.now() / 1000) + 900;

function fakeJwt(role: string): string {
  const b64 = (o: object) => btoa(JSON.stringify(o)).replace(/=+$/, "");
  return `${b64({ alg: "HS256" })}.${b64({
    sub: "dddd0000-0000-0000-0000-000000000002",
    email: "creator@synthcrate.test",
    "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": role,
    exp: EXP,
  })}.sig`;
}

function makeStore() {
  return configureStore({ reducer: { auth: authReducer } });
}

function okFetch(role = "creator") {
  return vi.fn(async () => new Response(JSON.stringify({ accessToken: fakeJwt(role), refreshToken: "refresh" }), { status: 200 }));
}

describe("devAutoSignIn", () => {
  beforeEach(() => { localStorage.clear(); sessionStorage.clear(); });
  afterEach(() => vi.restoreAllMocks());

  it("signs in as the creator demo account by default", async () => {
    const store = makeStore();
    const fetchImpl = okFetch();

    await devAutoSignIn(store, fetchImpl);

    expect(fetchImpl).toHaveBeenCalledWith("/api/v1/dev/sign-in", expect.objectContaining({
      method: "POST", body: JSON.stringify({ role: "creator" }),
    }));
    expect(store.getState().auth.token).toBe(fakeJwt("creator"));
    expect(store.getState().auth.refreshToken).toBe("refresh");
  });

  it("asks for the remembered role", async () => {
    localStorage.setItem(DEV_MODE_KEY, "admin");
    const fetchImpl = okFetch("admin");

    await devAutoSignIn(makeStore(), fetchImpl);

    expect(fetchImpl).toHaveBeenCalledWith("/api/v1/dev/sign-in", expect.objectContaining({ body: JSON.stringify({ role: "admin" }) }));
  });

  it("does nothing in signed-out mode", async () => {
    localStorage.setItem(DEV_MODE_KEY, "signed-out");
    const fetchImpl = okFetch();

    await devAutoSignIn(makeStore(), fetchImpl);

    expect(fetchImpl).not.toHaveBeenCalled();
  });

  it("keeps an existing session instead of replacing it", async () => {
    localStorage.setItem("auth_token", fakeJwt("listener"));
    const store = makeStore();
    const fetchImpl = okFetch();

    await devAutoSignIn(store, fetchImpl);

    expect(fetchImpl).not.toHaveBeenCalled();
    expect(store.getState().auth.token).toBe(fakeJwt("listener"));
  });

  it("stays signed out and warns when the API refuses", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const store = makeStore();

    await devAutoSignIn(store, vi.fn(async () => new Response("", { status: 404 })));

    expect(store.getState().auth.token).toBeNull();
    expect(warn).toHaveBeenCalledWith(expect.stringContaining("HTTP 404"));
  });

  it("stays signed out when the API is unreachable", async () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});
    const store = makeStore();

    await devAutoSignIn(store, vi.fn(async () => { throw new TypeError("fetch failed"); }));

    expect(store.getState().auth.token).toBeNull();
  });

  it("ignores an unknown stored mode", () => {
    localStorage.setItem(DEV_MODE_KEY, "root");
    expect(readDevMode()).toBe("creator");
  });
});

describe("switchDevMode", () => {
  beforeEach(() => { localStorage.clear(); sessionStorage.clear(); });

  it("remembers the mode, ends the session and reloads", () => {
    localStorage.setItem("auth_token", fakeJwt("creator"));
    const store = makeStore();
    const reload = vi.fn();

    switchDevMode(store, "listener", reload);

    expect(localStorage.getItem(DEV_MODE_KEY)).toBe("listener");
    expect(store.getState().auth.token).toBeNull();
    expect(localStorage.getItem("auth_token")).toBeNull();
    expect(reload).toHaveBeenCalledOnce();
  });
});
