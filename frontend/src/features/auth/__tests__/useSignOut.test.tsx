import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";
import { Provider } from "react-redux";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import type { ReactNode } from "react";

import { store } from "@/app/store";
import { setCredentials } from "@/features/auth/authSlice";
import { useSignOut } from "@/features/auth/useSignOut";
import { Role } from "@/shared/types/roles";

const API = "http://localhost/api/v1";
let sent: { refreshToken: string; authorization: string | null }[] = [];

const server = setupServer(
  http.post(`${API}/auth/logout`, async ({ request }) => {
    const body = (await request.json()) as { refreshToken: string };
    sent.push({ refreshToken: body.refreshToken, authorization: request.headers.get("Authorization") });
    return new HttpResponse(null, { status: 204 });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
beforeEach(() => { sent = []; });
afterEach(() => { server.resetHandlers(); cleanup(); localStorage.clear(); sessionStorage.clear(); });
afterAll(() => server.close());

const wrapper = ({ children }: { children: ReactNode }) => <Provider store={store}>{children}</Provider>;

function signIn(token = "access") {
  store.dispatch(setCredentials({
    token, refreshToken: "session.secret", role: Role.Listener,
    user: { id: "u1", email: "lena@example.com" },
  }));
}

describe("useSignOut (D68, SE5)", () => {
  it("forgets the tokens at once, and tells the server which session to end", async () => {
    signIn();
    const { result } = renderHook(() => useSignOut(), { wrapper });

    act(() => { result.current(); });

    expect(store.getState().auth.token).toBeNull();
    expect(localStorage.getItem("auth_refresh_token")).toBeNull();
    await waitFor(() => { expect(sent).toHaveLength(1); });
    expect(sent[0]).toEqual({ refreshToken: "session.secret", authorization: null });
  });

  it("offline, this device is still signed out", async () => {
    let tried = 0;
    server.use(http.post(`${API}/auth/logout`, () => { tried += 1; return HttpResponse.error(); }));
    signIn();
    const { result } = renderHook(() => useSignOut(), { wrapper });

    act(() => { result.current(); });
    await waitFor(() => { expect(tried).toBe(1); });

    expect(store.getState().auth.token).toBeNull();
    expect(store.getState().ui.sessionExpired).toBe(false);
  });

  it("with an expired access token it ends the session without renewing it first", async () => {
    // A request to auth/refresh would fail this test: nothing handles it.
    const expired = `${btoa("{}")}.${btoa(JSON.stringify({ sub: "u1", exp: 1 }))}.sig`;
    signIn(expired);
    const { result } = renderHook(() => useSignOut(), { wrapper });

    act(() => { result.current(); });

    await waitFor(() => { expect(sent).toHaveLength(1); });
    expect(store.getState().auth.token).toBeNull();
  });

  it("signed out already, it sends nothing", async () => {
    const { result } = renderHook(() => useSignOut(), { wrapper });

    act(() => { result.current(); });
    await act(async () => { await new Promise((r) => setTimeout(r, 20)); });

    expect(sent).toHaveLength(0);
  });
});
