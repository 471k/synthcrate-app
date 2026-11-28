import { describe, it, expect, afterEach, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { createMemoryRouter, RouterProvider } from "react-router-dom";

import authReducer from "@/features/auth/authSlice";

// The Billing switch on (it is read at build time, so the module is mocked before the router is imported). With it
// on, the dormant module's public pages are routed again (UX9, 2026-11-28); router.test.tsx covers the switch off.
vi.mock("@/shared/config/features", () => ({
  FEATURES: { billing: true, payments: false, promoCodes: false, referrals: false },
}));
vi.mock("@/features/public/publicApi", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/features/public/publicApi")>();
  return { ...actual, useGetPublicPlansQuery: () => ({ data: [], isLoading: false, isError: false }) };
});

const { routes } = await import("@/app/router");

function renderAt(path: string) {
  // Signed out: the auth slice's initial state (no stored session in the test environment).
  const store = configureStore({ reducer: { auth: authReducer } });
  const testRouter = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <Provider store={store}>
      <RouterProvider router={testRouter} />
    </Provider>,
  );
  return testRouter;
}

describe("public routes with the Billing switch on", () => {
  afterEach(cleanup);

  it("renders Pricing at /pricing", async () => {
    const testRouter = renderAt("/pricing");
    expect(await screen.findByRole("heading", { level: 1, name: /pricing/i })).toBeInTheDocument();
    expect(testRouter.state.location.pathname).toBe("/pricing");
  });

  it("renders the Refund Policy at /refund-policy", async () => {
    const testRouter = renderAt("/refund-policy");
    expect(await screen.findByRole("heading", { level: 1, name: /refund policy/i })).toBeInTheDocument();
    expect(testRouter.state.location.pathname).toBe("/refund-policy");
  });

  it("still sends the deleted /features and /faq home", async () => {
    const testRouter = renderAt("/features");
    await vi.waitFor(() => expect(testRouter.state.location.pathname).toBe("/"));
  });
});
