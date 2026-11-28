import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { moderationApi } from "@/features/moderation/moderationApi";
import { ReportDialog } from "@/features/moderation/components/ReportDialog";
import { ModerationNoticesPage } from "@/features/moderation/components/ModerationNoticesPage";
import { ModerationQueuePage } from "@/features/moderation/components/ModerationQueuePage";

const API = "http://localhost/api/v1";
const STATEMENT = {
  decisionId: "d1", decidedAt: "2026-11-28T09:00:00Z", targetType: "Track", targetId: "t1", targetTitle: "Night Drive",
  action: "TakeDown", groundCode: "RightsInfringement", groundText: "[PLACEHOLDER: Legal wording pending] Infringement of someone else's rights in the work.",
  factsAndCircumstances: "The reporter showed an earlier release.", basedOnNotice: true, automatedMeans: false, territorialScope: "global",
  redressInfo: "[PLACEHOLDER: Legal wording pending] You can appeal this decision within 30 days.", appealWindowDays: 30,
};
const REPORT = {
  id: "r1", reason: "RightsClaim", status: "Open", priority: "High", assignedAdminId: null, reporterUserId: null,
  reporterName: "Rights Holder", reporterEmail: "rh@test.local", goodFaithConfirmed: true, explanationText: "It is my recording.",
  claimedWorkUrl: "https://example.org/original", impersonatedPartyName: null, createdAt: "2026-11-28T08:00:00Z", reporterNotifiedAt: null,
  target: { type: "Track", id: "t1", title: "Night Drive", status: "Published", creatorArtistId: "a1", creatorName: "Ana Kola", publicPath: "/track/night-drive" },
  otherOpenReportsOnTarget: 0, notes: [], decisions: [],
};

let reports: unknown[] = [];
let decisions: unknown[] = [];
let appeals: unknown[] = [];
let notices: unknown[] = [];
const server = setupServer(
  http.post(`${API}/reports`, async ({ request }) => {
    reports.push(await request.json());
    return new HttpResponse(null, { status: 202 });
  }),
  http.get(`${API}/platform/moderation/reports`, () => HttpResponse.json({
    items: [{ id: "r1", targetType: "Track", targetId: "t1", targetTitle: "Night Drive", reason: "RightsClaim", status: "Open",
      priority: "High", assignedAdminId: null, isAnonymous: true, createdAt: "2026-11-28T08:00:00Z" }],
    totalCount: 1, page: 1, pageSize: 25,
  })),
  http.get(`${API}/platform/moderation/reports/r1`, () => HttpResponse.json(REPORT)),
  http.post(`${API}/platform/moderation/reports/r1/decisions`, async ({ request }) => {
    decisions.push(await request.json());
    return HttpResponse.json({ id: "d1" }, { status: 201 });
  }),
  http.get(`${API}/platform/moderation/flags`, () => HttpResponse.json([])),
  http.get(`${API}/platform/moderation/appeals`, () => HttpResponse.json([])),
  http.get(`${API}/platform/moderation/protected-names`, () => HttpResponse.json([])),
  http.get(`${API}/creator/moderation`, () => HttpResponse.json(notices)),
  http.post(`${API}/creator/moderation/d1/appeal`, async ({ request }) => {
    appeals.push(await request.json());
    return HttpResponse.json({});
  }),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); reports = []; decisions = []; appeals = []; notices = []; });
afterAll(() => server.close());

function renderWith(element: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [moderationApi.reducerPath]: moderationApi.reducer },
    middleware: (gd) => gd().concat(moderationApi.middleware),
  });
  render(<Provider store={store}><MemoryRouter>{element}</MemoryRouter></Provider>);
}

describe("ReportDialog", () => {
  it("opens from the keyboard, sends a simple report, and keeps the honeypot away from people", async () => {
    const user = userEvent.setup();
    renderWith(<ReportDialog targetType="Track" targetId="t1" targetTitle="Night Drive" />);
    await user.tab();
    expect(screen.getByRole("button", { name: /report/i })).toHaveFocus();
    await user.keyboard("{Enter}");
    const dialog = await screen.findByRole("dialog", { name: /report .night drive./i });

    const honeypot = dialog.querySelector("#report-website") as HTMLInputElement;
    expect(honeypot).toHaveAttribute("tabindex", "-1");
    expect(honeypot.closest("[aria-hidden='true']")).not.toBeNull();
    expect(within(dialog).queryByRole("textbox", { name: "Website" })).toBeNull();

    await user.selectOptions(within(dialog).getByLabelText(/what is wrong/i), "Spam");
    await user.type(within(dialog).getByLabelText(/details/i), "Repost farm.");
    await user.click(within(dialog).getByRole("button", { name: /send report/i }));

    expect(await screen.findByText(/your report was sent/i)).toBeInTheDocument();
    expect(reports).toEqual([expect.objectContaining({ targetType: "Track", targetId: "t1", reason: "Spam", explanationText: "Repost farm." })]);
    expect((reports[0] as Record<string, unknown>).website).toBeUndefined();
  });

  it("asks a rights holder for contact details and good faith before sending", async () => {
    const user = userEvent.setup();
    renderWith(<ReportDialog targetType="Track" targetId="t1" targetTitle="Night Drive" />);
    await user.click(screen.getByRole("button", { name: /report/i }));
    const dialog = await screen.findByRole("dialog");
    await user.selectOptions(within(dialog).getByLabelText(/what is wrong/i), "RightsClaim");
    await user.type(within(dialog).getByLabelText(/details/i), "My recording.");
    await user.click(within(dialog).getByRole("button", { name: /send report/i }));

    expect(await within(dialog).findByText("Enter your name.")).toBeInTheDocument();
    expect(within(dialog).getByText("Confirm the statement to send this report.")).toBeInTheDocument();
    expect(within(dialog).getByLabelText(/your name/i)).toHaveAttribute("aria-invalid", "true");
    expect(reports).toHaveLength(0);

    await user.type(within(dialog).getByLabelText(/your name/i), "Rights Holder");
    await user.type(within(dialog).getByLabelText(/your email/i), "rh@test.local");
    await user.click(within(dialog).getByLabelText(/good faith/i));
    await user.click(within(dialog).getByRole("button", { name: /send report/i }));
    await waitFor(() => expect(reports).toHaveLength(1));
    expect(reports[0]).toEqual(expect.objectContaining({ reason: "RightsClaim", reporterEmail: "rh@test.local", goodFaithConfirmed: true }));
  });
});

describe("ModerationQueuePage", () => {
  it("lists reports and asks for confirmation before a take-down: cancel sends nothing, confirm sends it", async () => {
    const user = userEvent.setup();
    renderWith(<ModerationQueuePage />);
    await user.click(await screen.findByRole("button", { name: /night drive/i }));
    const drawer = await screen.findByRole("dialog");
    expect(await within(drawer).findByText("It is my recording.")).toBeInTheDocument();
    expect(within(drawer).getByText(/not opened by the server/)).toBeInTheDocument();

    await user.selectOptions(within(drawer).getByLabelText("Action"), "TakeDown");
    await user.selectOptions(within(drawer).getByLabelText("Ground"), "RightsInfringement");
    await user.type(within(drawer).getByLabelText(/facts and circumstances/i), "Earlier release shown.");
    await user.click(within(drawer).getByRole("button", { name: /record decision/i }));

    const confirm = await screen.findByRole("alertdialog");
    expect(within(confirm).getByText(/take down "night drive"\?/i)).toBeInTheDocument();
    await user.click(within(confirm).getByRole("button", { name: "Cancel" }));
    expect(decisions).toHaveLength(0);

    await user.click(within(drawer).getByRole("button", { name: /record decision/i }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Take down" }));
    await waitFor(() => expect(decisions).toEqual([
      { action: "TakeDown", groundCode: "RightsInfringement", factsAndCircumstances: "Earlier release shown.", countsAsStrike: false },
    ]));
  });

  it("asks for confirmation before dismissing a report (risk-areas P8)", async () => {
    const user = userEvent.setup();
    renderWith(<ModerationQueuePage />);
    await user.click(await screen.findByRole("button", { name: /night drive/i }));
    const drawer = await screen.findByRole("dialog");
    await user.selectOptions(await within(drawer).findByLabelText("Action"), "Dismiss");
    await user.type(within(drawer).getByLabelText(/facts and circumstances/i), "Not a rights issue.");
    await user.click(within(drawer).getByRole("button", { name: /record decision/i }));
    const confirm = await screen.findByRole("alertdialog");
    expect(within(confirm).getByText("Dismiss this report?")).toBeInTheDocument();
    await user.click(within(confirm).getByRole("button", { name: "Cancel" }));
    expect(decisions).toHaveLength(0);
    await user.click(within(drawer).getByRole("button", { name: /record decision/i }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Dismiss" }));
    await waitFor(() => expect(decisions).toHaveLength(1));
  });

  it("sends a warning straight away, without a confirmation step", async () => {
    const user = userEvent.setup();
    renderWith(<ModerationQueuePage />);
    await user.click(await screen.findByRole("button", { name: /night drive/i }));
    const drawer = await screen.findByRole("dialog");
    await user.selectOptions(await within(drawer).findByLabelText("Action"), "Warn");
    await user.type(within(drawer).getByLabelText(/facts and circumstances/i), "First notice.");
    await user.click(within(drawer).getByRole("button", { name: /record decision/i }));
    await waitFor(() => expect(decisions).toHaveLength(1));
    expect(screen.queryByRole("alertdialog")).toBeNull();
  });

  it("shows an error state with a retry when the queue cannot load", async () => {
    server.use(http.get(`${API}/platform/moderation/reports`, () => HttpResponse.json({ message: "down" }, { status: 500 })));
    renderWith(<ModerationQueuePage />);
    expect(await screen.findByText(/the reports could not be loaded/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /try again/i })).toBeInTheDocument();
  });
});

describe("ModerationNoticesPage", () => {
  it("says so when there are no notices", async () => {
    renderWith(<ModerationNoticesPage />);
    expect(await screen.findByText("No notices")).toBeInTheDocument();
  });

  it("shows the frozen statement and sends an appeal", async () => {
    notices = [{ decisionId: "d1", action: "TakeDown", decidedAt: STATEMENT.decidedAt, statement: STATEMENT, canAppeal: true,
      appealDeadline: "2026-12-28T09:00:00Z", appealStatus: null, appealOutcomeNote: null }];
    const user = userEvent.setup();
    renderWith(<ModerationNoticesPage />);
    expect(await screen.findByText(STATEMENT.groundText)).toBeInTheDocument();
    expect(screen.getByText("The reporter showed an earlier release.")).toBeInTheDocument();
    const send = screen.getByRole("button", { name: /send appeal/i });
    expect(send).toBeDisabled();

    await user.type(screen.getByLabelText(/appeal this decision/i), "I made it; session files attached.");
    await user.click(send);
    await waitFor(() => expect(appeals).toEqual([{ appealText: "I made it; session files attached." }]));
    expect(await screen.findByText("Your appeal was sent.")).toBeInTheDocument();
  });

  it("shows where an appeal stands instead of the form", async () => {
    notices = [{ decisionId: "d1", action: "TakeDown", decidedAt: STATEMENT.decidedAt, statement: STATEMENT, canAppeal: false,
      appealDeadline: "2026-12-28T09:00:00Z", appealStatus: "Rejected", appealOutcomeNote: "The decision stands." }];
    renderWith(<ModerationNoticesPage />);
    expect(await screen.findByText(/appeal not upheld/i)).toBeInTheDocument();
    expect(screen.getByText("The decision stands.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /send appeal/i })).toBeNull();
  });
});
