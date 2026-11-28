import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";

import uiReducer from "@/features/ui/uiSlice";
import authReducer from "@/features/auth/authSlice";
import { PlanLimitBanner } from "@/shared/components/PlanLimitBanner";

function makeStore(planLimitError: string | null, role: "label_manager" | "creator" | "listener" | null = "label_manager") {
  return configureStore({
    reducer: { auth: authReducer, ui: uiReducer },
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: null, token: null, role } as any,
      ui:   { readOnlyError: null, sessionExpired: false, planLimitError },
    },
  });
}

const DEFAULT_MESSAGE = "This studio's plan allows up to 6 artists. Upgrade the plan to continue.";

function renderBanner(
  message: string | null = DEFAULT_MESSAGE,
  role: "label_manager" | "creator" | "listener" | null = "label_manager",
) {
  render(
    <Provider store={makeStore(message, role)}>
      <MemoryRouter>
        <PlanLimitBanner />
      </MemoryRouter>
    </Provider>,
  );
}

describe("PlanLimitBanner", () => {
  it("does not render when planLimitError is null", () => {
    renderBanner(null);
    expect(screen.queryByRole("button", { name: /dismiss/i })).not.toBeInTheDocument();
  });

  it("renders the message when planLimitError is set", () => {
    renderBanner("This studio's plan allows up to 6 artists. Upgrade the plan to continue.");
    expect(screen.getByText(/allows up to 6 artists/i)).toBeInTheDocument();
  });

  it("shows an upgrade link to /billing for role owner", () => {
    renderBanner(DEFAULT_MESSAGE, "label_manager");
    const link = screen.getByRole("link", { name: /manage subscription/i });
    expect(link.getAttribute("href")).toContain("/billing");
  });

  it("does not show an upgrade link for role artist", () => {
    renderBanner(DEFAULT_MESSAGE, "creator");
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByText(/this account has reached a plan limit/i)).toBeInTheDocument();
    expect(screen.queryByText(/ask the studio owner/i)).not.toBeInTheDocument();
  });

  it("does not show an upgrade link for role client", () => {
    renderBanner(DEFAULT_MESSAGE, "listener");
    expect(screen.queryByRole("link", { name: /manage subscription/i })).not.toBeInTheDocument();
    expect(screen.getByText(/this account has reached a plan limit/i)).toBeInTheDocument();
    expect(screen.queryByText(/ask the studio owner/i)).not.toBeInTheDocument();
  });

  it("dismiss button clears the state", async () => {
    const user = userEvent.setup();
    renderBanner("Plan limit reached.");
    await user.click(screen.getByRole("button", { name: /dismiss/i }));
    expect(screen.queryByText(/plan limit reached/i)).not.toBeInTheDocument();
  });
});
