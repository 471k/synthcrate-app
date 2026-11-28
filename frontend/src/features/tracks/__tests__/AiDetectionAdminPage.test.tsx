import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { AiDetectionAdminPage } from "@/features/tracks/components/AiDetectionAdminPage";
import { FLAG_TYPE_LABELS, flagTypeLabel, type ModerationFlagType } from "@/features/moderation/moderation.types";
import type { AdminAiScan, AiDetectionStatus } from "@/features/tracks/tracks.types";

const API = "http://localhost/api/v1";
const STATUS: AiDetectionStatus = {
  enabled: true, configured: true, vendorTermsReviewed: false, vendor: "ShLabs", usedToday: 12, limitPerDay: 500,
  usedThisMonth: 140, limitPerMonth: 10000, vendorRemainingDaily: 488, vendorRemainingMonthly: 9860, pausedUntil: null,
  pending: 3, failedLast7Days: 1, tracksInScope: 900, rescanIntervalDays: 30, backlogFitsInterval: true, fullRescanDays: 2,
};
const SCAN: AdminAiScan = {
  id: "s1", trackId: "t1", trackTitle: "Night Drive", trackSlug: "night-drive", creatorName: "Ana Kola", trigger: "Upload",
  status: "Completed", priority: 0, attempts: 1, requestedAt: "2026-11-28T09:00:00Z", startedAt: "2026-11-28T09:00:05Z",
  completedAt: "2026-11-28T09:00:12Z", nextAttemptAt: null, vendor: "ShLabs", vendorModelVersion: "v4.3", audioSource: "full",
  durationSeconds: 185, analyzedDurationSeconds: null, probabilityAi: 97.3, confidence: 91.2, prediction: "PureAi",
  mostLikelyGenerator: "Suno", vocalsAiProbability: 93.5, instrumentalAiProbability: null, windowCount: 18, aiWindowCount: 15,
  aiInvolvementPercent: 83, meanWindowAiScore: 78.4, chunkThresholdUsed: 50, failureCode: null, scoreHidden: false, scoreHiddenReason: null,
};

let status: AiDetectionStatus = STATUS;
let scans: AdminAiScan[] = [SCAN];
let rescans: string[] = [];
let visibility: unknown[] = [];
const server = setupServer(
  http.get(`${API}/platform/ai-detection/status`, () => HttpResponse.json(status)),
  http.get(`${API}/platform/ai-detection/scans`, () => HttpResponse.json({ items: scans, totalCount: scans.length, page: 1, pageSize: 50 })),
  http.get(`${API}/platform/ai-detection/scans/s1`, () => HttpResponse.json({ scan: SCAN, vendorResponseJson: "{\"result\":{\"prediction\":\"Pure AI Generated\"}}" })),
  http.post(`${API}/platform/tracks/:id/ai-detection/rescan`, ({ params }) => { rescans.push(String(params.id)); return HttpResponse.json({ ...SCAN, id: "s2", status: "Pending" }); }),
  http.put(`${API}/platform/tracks/:id/ai-detection/visibility`, async ({ request }) => { visibility.push(await request.json()); return new HttpResponse(null, { status: 204 }); }),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); status = STATUS; scans = [SCAN]; rescans = []; visibility = []; });
afterAll(() => server.close());

function renderPage(path = "/platform/ai-detection") {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><MemoryRouter initialEntries={[path]}><AiDetectionAdminPage /></MemoryRouter></Provider>);
}

/** The table row (the mobile cards render in jsdom too, so pick the link that sits in a table row). */
async function firstRow(): Promise<HTMLElement> {
  const links = await screen.findAllByRole("link", { name: "Night Drive" });
  const row = links.map((l) => l.closest("tr")).find((r): r is HTMLTableRowElement => r !== null);
  if (!row) throw new Error("No table row for Night Drive");
  return row;
}

describe("AiDetectionAdminPage (AI detection P6.1)", () => {
  it("shows the status card for a configured setup", async () => {
    renderPage();
    expect(await screen.findByText("On and configured")).toBeInTheDocument();
    expect(screen.getByText("SH Labs")).toBeInTheDocument();
    expect(screen.getByText("12 of 500")).toBeInTheDocument();
    expect(screen.getByText("140 of 10000")).toBeInTheDocument();
    expect(screen.getByText("488 today, 9860 this month")).toBeInTheDocument();
    expect(screen.getByText("Not paused")).toBeInTheDocument();
    expect(screen.getByText("Yes")).toBeInTheDocument();
  });

  it("says when detection is not configured, when it is paused, and when the backlog does not fit", async () => {
    status = { ...STATUS, configured: false, pausedUntil: "2026-11-28T10:00:00Z", backlogFitsInterval: false, fullRescanDays: 42 };
    renderPage();
    expect(await screen.findByText("On, but not configured (scans wait)")).toBeInTheDocument();
    expect(screen.queryByText("Not paused")).not.toBeInTheDocument();
    expect(screen.getByText("No")).toBeInTheDocument();
    expect(screen.getByText(/At the current limit, a full rescan takes about 42 days\. Raise the plan limit or lengthen AiDetection:RescanIntervalDays\./)).toBeInTheDocument();
  });

  it("shows the launch banner while Legal has not reviewed the vendor's terms, and hides it once they have", async () => {
    renderPage();
    expect(await screen.findByText(/Legal must review SH Labs' data terms/)).toBeInTheDocument();
    cleanup();
    status = { ...STATUS, vendorTermsReviewed: true };
    renderPage();
    await screen.findByText("On and configured");
    expect(screen.queryByText(/Legal must review SH Labs' data terms/)).not.toBeInTheDocument();
  });

  it("shows loading, then an error with Try again, for the scans table", async () => {
    server.use(http.get(`${API}/platform/ai-detection/scans`, async () => { await delay("infinite"); return HttpResponse.json({}); }));
    renderPage();
    expect(screen.getByText("Loading scans…")).toBeInTheDocument();
    cleanup();
    server.use(http.get(`${API}/platform/ai-detection/scans`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderPage();
    expect(await screen.findByText("The scans could not be loaded.")).toBeInTheDocument();
  });

  it("shows the empty state", async () => {
    scans = [];
    renderPage();
    expect(await screen.findByText("No scans yet. New uploads are scanned within minutes when detection is configured.")).toBeInTheDocument();
  });

  it("lists scans and opens one in the drawer with its raw response", async () => {
    renderPage();
    const row = await firstRow();
    expect(within(row).getByText("83%")).toBeInTheDocument();
    expect(within(row).getByText("Fully AI")).toBeInTheDocument();
    await userEvent.click(within(row).getByRole("button", { name: "Details" }));
    const drawer = await screen.findByRole("dialog", { name: "AI scan" });
    expect(await within(drawer).findByLabelText("Vendor response JSON")).toHaveTextContent("Pure AI Generated");
    expect(within(drawer).getByText("15 / 18")).toBeInTheDocument();
  });

  it("asks before a rescan: cancel sends nothing, confirm queues it", async () => {
    renderPage();
    const row = await firstRow();
    await userEvent.click(within(row).getByRole("button", { name: "Rescan now" }));
    let dialog = await screen.findByRole("alertdialog", { name: "Queue a new scan for this track?" });
    expect(within(dialog).getByText("It uses one request from today's quota.")).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(rescans).toEqual([]);

    await userEvent.click(within(await firstRow()).getByRole("button", { name: "Rescan now" }));
    dialog = await screen.findByRole("alertdialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "Rescan now" }));
    expect(await screen.findByText('A new scan is queued for "Night Drive".')).toBeInTheDocument();
    expect(rescans).toEqual(["t1"]);
  });

  it("needs a reason to hide a public score, and cancel sends nothing", async () => {
    renderPage();
    await userEvent.click(within(await firstRow()).getByRole("button", { name: "Hide public score" }));
    let dialog = await screen.findByRole("alertdialog", { name: "Hide the AI score on this track's public page?" });
    expect(within(dialog).getByText("The creator still sees it.")).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Hide public score" }));
    expect(within(dialog).getByText("Give a reason for hiding the score.")).toBeInTheDocument();
    expect(visibility).toEqual([]);
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(visibility).toEqual([]);

    await userEvent.click(within(await firstRow()).getByRole("button", { name: "Hide public score" }));
    dialog = await screen.findByRole("alertdialog");
    await userEvent.type(within(dialog).getByLabelText("Reason"), "Creator disputes the scan");
    await userEvent.click(within(dialog).getByRole("button", { name: "Hide public score" }));
    expect(await screen.findByText('The AI score on "Night Drive" is hidden from its public page.')).toBeInTheDocument();
    expect(visibility).toEqual([{ hidden: true, reason: "Creator disputes the scan" }]);
  });

  it("offers Show public score for a hidden one", async () => {
    scans = [{ ...SCAN, scoreHidden: true, scoreHiddenReason: "Disputed" }];
    renderPage();
    await userEvent.click(within(await firstRow()).getByRole("button", { name: "Show public score" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Show public score" }));
    expect(await screen.findByText('The AI score on "Night Drive" is public again.')).toBeInTheDocument();
    expect(visibility).toEqual([{ hidden: false, reason: null }]);
  });
});

describe("FLAG_TYPE_LABELS (AI detection P6.2)", () => {
  it("labels all seven flag types, and shows an unknown one as sent", () => {
    const types: ModerationFlagType[] = ["DuplicateAudio", "ProtectedNameMatch", "RepeatOffenderThreshold", "ReporterAbuse",
      "AiScanScoresHuman", "AiVocalsDeclarationMismatch", "AiScanReviewRequested"];
    for (const t of types) expect(FLAG_TYPE_LABELS[t]).toBeTruthy();
    expect(flagTypeLabel("AiScanScoresHuman")).toBe("Scores as human-made");
    expect(flagTypeLabel("AiVocalsDeclarationMismatch")).toBe("Vocals don't match the declaration");
    expect(flagTypeLabel("AiScanReviewRequested")).toBe("Creator asked for an AI review");
    expect(flagTypeLabel("SomethingNew")).toBe("SomethingNew");
  });
});
