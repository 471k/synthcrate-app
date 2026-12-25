import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { renderHook, act, cleanup } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore, type EnhancedStore } from "@reduxjs/toolkit";
import React from "react";

import authReducer from "@/features/auth/authSlice";
import { Role } from "@/shared/types/roles";
import notificationsReducer from "@/features/notifications/notificationsSlice";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { useSignalR } from "../useSignalR";

// ── SignalR mock ───────────────────────────────────────────────────────────────
// vi.mock is hoisted above imports by Vitest's static analysis, so variables
// defined with vi.hoisted() are guaranteed to exist when the factory runs.

const { mockOn, mockStart, mockInvoke, mockStop, eventHandlers } = vi.hoisted(() => {
  const eventHandlers: Record<string, () => void> = {};
  return {
    eventHandlers,
    mockStop:   vi.fn().mockResolvedValue(undefined),
    mockInvoke: vi.fn().mockResolvedValue(undefined),
    mockStart:  vi.fn().mockResolvedValue(undefined),
    mockOn:     vi.fn((event: string, handler: () => void) => {
      eventHandlers[event] = handler;
    }),
  };
});

vi.mock("@microsoft/signalr", () => {
  // HubConnectionBuilder is used with `new`, so the mock must be a constructor.
  function HubConnectionBuilder(this: Record<string, unknown>) {
    this.withUrl               = vi.fn().mockReturnValue(this);
    this.withAutomaticReconnect = vi.fn().mockReturnValue(this);
    this.configureLogging      = vi.fn().mockReturnValue(this);
    this.build                 = vi.fn(() => ({
      on:     mockOn,
      start:  mockStart,
      invoke: mockInvoke,
      stop:   mockStop,
      onreconnecting: vi.fn(),
    }));
  }

  return {
    HubConnectionBuilder,
    LogLevel: { Warning: 2 },
  };
});

// ── Store helper ───────────────────────────────────────────────────────────────

// eslint-disable-next-line @typescript-eslint/no-explicit-any
function makeStore(): EnhancedStore<any> {
  return configureStore({
    reducer: {
      auth:                              authReducer,
      notifications:                     notificationsReducer,
      [notificationsApi.reducerPath]:    notificationsApi.reducer,
    },
    middleware: (gd) =>
      gd().concat(
        notificationsApi.middleware,
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      ) as any,
    preloadedState: {
      auth: {
        user:                { id: "u1", email: "owner@test.com" },
        token:               "fake-jwt-token",
        role:                Role.LabelManager,
        pendingReferralCode: null,
        refreshToken:        null,
      },
    },
  });
}

function renderSignalR(store: ReturnType<typeof makeStore>) {
  const wrapper = ({ children }: { children: React.ReactNode }) => (
    <Provider store={store}>{children}</Provider>
  );
  return renderHook(() => useSignalR(), { wrapper });
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("useSignalR", () => {
  let store: ReturnType<typeof makeStore>;
  let dispatchSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    for (const key of Object.keys(eventHandlers)) delete eventHandlers[key];
    mockOn.mockClear();
    mockStart.mockClear();
    mockInvoke.mockClear();
    mockStop.mockClear();

    store       = makeStore();
    dispatchSpy = vi.spyOn(store, "dispatch");
  });

  afterEach(() => {
    cleanup();
    vi.clearAllMocks();
  });

  // ── Connection lifecycle ─────────────────────────────────────────────────────

  // The template joined the caller's studio group (JoinStudio); since P2 the server adds each connection to its own
  // user's group on connect, so the client invokes nothing after start.
  it("opens a connection with a token and invokes no group join", async () => {
    renderSignalR(store);
    await act(async () => { /* flush */ });
    expect(mockStart).toHaveBeenCalledTimes(1);
    expect(mockInvoke).not.toHaveBeenCalled();
  });

  it("does not open a connection when token is absent", () => {
    const noAuthStore = configureStore({
      reducer: {
        auth:                           authReducer,
        [notificationsApi.reducerPath]: notificationsApi.reducer,
      },
      preloadedState: {
        auth: { user: null, token: null, role: null, pendingReferralCode: null, refreshToken: null },
      },
    });

    const wrapper = ({ children }: { children: React.ReactNode }) => (
      <Provider store={noAuthStore}>{children}</Provider>
    );
    renderHook(() => useSignalR(), { wrapper });

    expect(mockStart).not.toHaveBeenCalled();
  });




  // ── Notification event ───────────────────────────────────────────────────────

  it("NotificationReceived dispatches notificationsApi tag invalidation", async () => {
    renderSignalR(store);
    await act(async () => { /* flush */ });
    dispatchSpy.mockClear();

    act(() => { eventHandlers["NotificationReceived"](); });

    const types = dispatchSpy.mock.calls.map(([a]: [unknown]) =>
      (a as { type: string }).type,
    );
    expect(types).toContain(notificationsApi.util.invalidateTags.type);
  });

  it("NotificationReceived increments the unread notification count", async () => {
    renderSignalR(store);
    await act(async () => { /* flush */ });

    expect(store.getState().notifications.unreadCount).toBe(0);

    act(() => { eventHandlers["NotificationReceived"](); });

    expect(store.getState().notifications.unreadCount).toBe(1);
  });

  it("NotificationReceived increments the unread count once per event", async () => {
    renderSignalR(store);
    await act(async () => { /* flush */ });

    act(() => {
      eventHandlers["NotificationReceived"]();
      eventHandlers["NotificationReceived"]();
      eventHandlers["NotificationReceived"]();
    });

    expect(store.getState().notifications.unreadCount).toBe(3);
  });
});
