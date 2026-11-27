import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { conductReportsApi } from "@/features/conduct-reports/conductReportsApi";
import { ConductReportsPage } from "@/features/conduct-reports/components/ConductReportsPage";
import type { ConductReportResponse } from "@/features/conduct-reports/conductReports.types";

vi.mock("sonner", () => ({ toast: { error: vi.fn(), success: vi.fn() } }));

const STANDARD_REPORT: ConductReportResponse = {
  id: "cr-1", artistId: "a1", artistName: "Maria Silva",
  category: "PoorServiceQuality", isHighSeverity: false,
  reason: "The line work was sloppy.", attachmentUrls: [],
  status: "Open", resolutionNote: null, resolvedAt: null, createdAt: "2026-08-02T00:00:00.000Z",
  reporterUserId: "u-reporter", reporterName: "Jane Doe",
};

const HIGH_SEVERITY_REPORT: ConductReportResponse = {
  ...STANDARD_REPORT,
  id: "cr-2", category: "SexualMisconduct", isHighSeverity: true,
  reporterUserId: "u-reporter-2", reporterName: "Jane Doe 2",
};

const server = setupServer(
  http.get("http://localhost/api/v1/studios/me/conduct-reports", () =>
    HttpResponse.json([STANDARD_REPORT, HIGH_SEVERITY_REPORT])),
  http.get("http://localhost/api/v1/artists/me/conduct-reports", () =>
    // Backend redaction always nulls these for the artist read — simulate a hypothetical
    // payload leak here on purpose, to prove the frontend ALSO never renders it even if the
    // API response were somehow wrong (belt-and-suspenders on top of the backend test).
    HttpResponse.json([{ ...STANDARD_REPORT, reporterUserId: "leaked-id", reporterName: "Leaked Name" }])),
  http.patch("http://localhost/api/v1/conduct-reports/:id/status", () => new HttpResponse(null, { status: 204 })),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

function makeStore(role: "label_manager" | "creator") {
  return configureStore({
    reducer: {
      auth: authReducer,
      [conductReportsApi.reducerPath]: conductReportsApi.reducer,
    },
    middleware: (gd) => gd().concat(conductReportsApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u1", email: `${role}@test.com` }, token: "fake", role } as any,
    },
  });
}

function renderPage(role: "label_manager" | "creator", initialPath = "/conduct-reports") {
  render(
    <Provider store={makeStore(role)}>
      <MemoryRouter initialEntries={[initialPath]}>
        <ConductReportsPage />
      </MemoryRouter>
    </Provider>,
  );
}

describe("ConductReportsPage — artist view", () => {
  it("never renders reporter identity, even when the API payload includes it", async () => {
    renderPage("creator");

    await screen.findByText(/poor service quality/i);

    expect(screen.queryByText(/leaked name/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/leaked-id/i)).not.toBeInTheDocument();
    expect(screen.getByText(/reported by anonymous/i)).toBeInTheDocument();
  });

  it("shows no status-change controls for the artist", async () => {
    const user = userEvent.setup();
    renderPage("creator");

    const toggle = await screen.findByRole("button", { name: /poor service quality/i, expanded: false });
    await user.click(toggle);
    const card = within(toggle.parentElement!);

    expect(card.queryByRole("button", { name: /^resolved$/i })).not.toBeInTheDocument();
    expect(card.queryByRole("button", { name: /^dismissed$/i })).not.toBeInTheDocument();
  });
});
