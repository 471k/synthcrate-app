import { describe, it, expect } from "vitest";
import { renderHook } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import type { ReactNode } from "react";
import React from "react";

import authReducer from "@/features/auth/authSlice";
import { hasPermission, usePermission } from "@/shared/hooks/usePermission";
import { Role } from "@/shared/types/roles";

// ── Pure function tests ───────────────────────────────────────────────────────

describe("hasPermission (pure)", () => {
  it("admin passes all role checks", () => {
    expect(hasPermission(Role.Admin, Role.Listener)).toBe(true);
    expect(hasPermission(Role.Admin, Role.Creator)).toBe(true);
    expect(hasPermission(Role.Admin, Role.LabelManager)).toBe(true);
    expect(hasPermission(Role.Admin, Role.Admin)).toBe(true);
  });

  it("owner passes owner, artist, client checks", () => {
    expect(hasPermission(Role.LabelManager, Role.Listener)).toBe(true);
    expect(hasPermission(Role.LabelManager, Role.Creator)).toBe(true);
    expect(hasPermission(Role.LabelManager, Role.LabelManager)).toBe(true);
  });

  it("owner fails admin check", () => {
    expect(hasPermission(Role.LabelManager, Role.Admin)).toBe(false);
  });

  it("artist passes artist, client checks", () => {
    expect(hasPermission(Role.Creator, Role.Listener)).toBe(true);
    expect(hasPermission(Role.Creator, Role.Creator)).toBe(true);
  });

  it("artist fails owner check", () => {
    expect(hasPermission(Role.Creator, Role.LabelManager)).toBe(false);
  });

  it("client passes client check only", () => {
    expect(hasPermission(Role.Listener, Role.Listener)).toBe(true);
    expect(hasPermission(Role.Listener, Role.Creator)).toBe(false);
  });

  it("null role fails all checks", () => {
    expect(hasPermission(null, Role.Listener)).toBe(false);
    expect(hasPermission(null, Role.Admin)).toBe(false);
  });
});

// ── Hook tests ────────────────────────────────────────────────────────────────

function makeStore(role: string | null) {
  return configureStore({
    reducer: { auth: authReducer },
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: null, token: null, role } as any,
    },
  });
}

function makeWrapper(role: string | null) {
  const store = makeStore(role);
  return function Wrapper({ children }: { children: ReactNode }) {
    return React.createElement(Provider, { store, children });
  };
}

describe("usePermission (hook)", () => {
  it("returns true when authenticated role meets requirement", () => {
    const { result } = renderHook(() => usePermission(Role.Creator), {
      wrapper: makeWrapper(Role.LabelManager),
    });
    expect(result.current).toBe(true);
  });

  it("returns false when authenticated role is insufficient", () => {
    const { result } = renderHook(() => usePermission(Role.LabelManager), {
      wrapper: makeWrapper(Role.Listener),
    });
    expect(result.current).toBe(false);
  });

  it("returns false when role is null (unauthenticated)", () => {
    const { result } = renderHook(() => usePermission(Role.Listener), {
      wrapper: makeWrapper(null),
    });
    expect(result.current).toBe(false);
  });
});
