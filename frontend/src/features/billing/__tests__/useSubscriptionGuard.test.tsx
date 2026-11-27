import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { renderHook, waitFor } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import type { ReactNode } from "react";
import authReducer from "@/features/auth/authSlice";
import { billingApi } from "../billingApi";
import { useSubscriptionGuard } from "../useSubscriptionGuard";
import { Role } from "@/shared/types/roles";
import { FEATURES } from "@/shared/config/features";

// Billing is a dormant module (P4): the guard reads the subscription only while its switch is on. The flag object is
// mutable here so each test can say which state it covers.
vi.mock("@/shared/config/features", () => ({
  FEATURES: { billing: true, payments: false, promoCodes: false, referrals: false },
}));

// The support-session and studio-suspension causes went with the studio features (Phi, 2026-11-25); the guard
// now reports only the dormant subscription, and only for the label manager.
let subscriptionStatus = "Active";
const server = setupServer(
  http.get("http://localhost/api/v1/billing/subscription", () => HttpResponse.json({ status: subscriptionStatus })),
);
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); subscriptionStatus = "Active"; (FEATURES as { billing: boolean }).billing = true; });
afterAll(() => server.close());

function renderGuard(role: Role) {
  const store = configureStore({
    reducer: { auth: authReducer, [billingApi.reducerPath]: billingApi.reducer },
    middleware: (gd) => gd().concat(billingApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u1", email: "o@x.com" }, token: "t", role } as any,
    },
  });
  const wrapper = ({ children }: { children: ReactNode }) => <Provider store={store}>{children}</Provider>;
  return renderHook(() => useSubscriptionGuard(), { wrapper });
}

describe("useSubscriptionGuard", () => {
  it("is not read-only for a label manager with an active subscription", async () => {
    const { result } = renderGuard(Role.LabelManager);
    await waitFor(() => expect(result.current.status).toBe("Active"));
    expect(result.current.isReadOnly).toBe(false);
    expect(result.current.cause).toBeNull();
  });

  it.each(["GracePeriod", "PastDue", "Cancelled"])("is read-only for a label manager whose subscription is %s", async (status) => {
    subscriptionStatus = status;
    const { result } = renderGuard(Role.LabelManager);
    await waitFor(() => expect(result.current.isReadOnly).toBe(true));
    expect(result.current.cause).toBe("subscription");
  });

  it("reads nothing and is never read-only while the Billing module is off", async () => {
    (FEATURES as { billing: boolean }).billing = false;
    subscriptionStatus = "Cancelled";
    let calls = 0;
    server.use(http.get("http://localhost/api/v1/billing/subscription", () => {
      calls++;
      return HttpResponse.json({ status: subscriptionStatus });
    }));
    const { result } = renderGuard(Role.LabelManager);
    await new Promise((r) => setTimeout(r, 100));
    expect(calls).toBe(0);
    expect(result.current.isReadOnly).toBe(false);
    expect(result.current.status).toBeUndefined();
  });

  it("reads nothing and is never read-only for a creator", async () => {
    subscriptionStatus = "Cancelled";
    const { result } = renderGuard(Role.Creator);
    await new Promise((r) => setTimeout(r, 100));
    expect(result.current.isReadOnly).toBe(false);
    expect(result.current.status).toBeUndefined();
  });
});
