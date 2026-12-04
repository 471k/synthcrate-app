import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { AiDetectionPanel, AI_DETECTION_HELP_HREF } from "@/features/tracks/components/AiDetectionPanel";
import { CreatorAiDetectionPanel } from "@/features/tracks/components/CreatorAiDetectionPanel";
import { DeclaredPart } from "@/features/tracks/components/ProvenanceBadge";
import type { CreatorAiDetection, PublicAiDetection } from "@/features/tracks/tracks.types";
import { v1Parts } from "./provenanceFixtures";

const API = "http://localhost/api/v1";

const SCORED: PublicAiDetection = {
  state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92,
  instrumentalAiPercent: 40, partialAnalysis: true, analyzedSeconds: 300, scannedAt: "2026-11-27T12:00:00Z", detectorVersion: "v4.3",
};
const EMPTY: PublicAiDetection = {
  state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null,
};
const CREATOR: CreatorAiDetection = {
  public: SCORED, hiddenByAdmin: false, latestStatus: "Completed", latestFailureCode: null, probabilityAi: 97.4, confidence: 91.6,
  declaredGenerator: "Suno", declaredVocals: "SyntheticVocals", reviewRequestOpen: false, hasCompletedScan: true,
  nextRescanDue: "2026-12-27T12:00:00Z", listenerState: "Scored",
};

let creator: CreatorAiDetection = CREATOR;
let reviewRequests = 0;
const server = setupServer(
  http.get(`${API}/creator/tracks/t1/ai-detection`, () => HttpResponse.json(creator)),
  http.post(`${API}/creator/tracks/t1/ai-detection/review-request`, () => {
    reviewRequests++;
    creator = { ...creator, reviewRequestOpen: true, latestStatus: "Pending" };
    return new HttpResponse(null, { status: 202 });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); creator = CREATOR; reviewRequests = 0; });
afterAll(() => server.close());

function renderCreator() {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><CreatorAiDetectionPanel trackId="t1" /></Provider>);
}

describe("AiDetectionPanel (public, AI detection P5.1)", () => {
  it("shows a scored result: the figure, an accessible meter, verdict, generator, stems and the footer", () => {
    render(<AiDetectionPanel detection={SCORED} />);
    expect(screen.getByRole("heading", { name: "AI detection" })).toBeInTheDocument();
    expect(screen.getByText("75% AI involvement")).toBeInTheDocument();
    const meter = screen.getByRole("meter", { name: "AI involvement 75 percent" });
    expect(meter).toHaveAttribute("aria-valuenow", "75");
    expect(meter).toHaveAttribute("aria-valuemin", "0");
    expect(meter).toHaveAttribute("aria-valuemax", "100");
    expect(screen.getByText("Verdict: Fully AI-generated")).toBeInTheDocument();
    expect(screen.getByText("Likely generator: Suno")).toBeInTheDocument();
    expect(screen.getByText("Vocals: 92% AI · Instrumental: 40% AI")).toBeInTheDocument();
    expect(screen.getByText(/Automated estimate by SH Labs, scanned .*2026, based on the first 5:00\. It can be wrong\./)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "What this means" })).toHaveAttribute("href", AI_DETECTION_HELP_HREF);
  });

  it("leaves out the parts the scan does not have", () => {
    render(<AiDetectionPanel detection={{ ...SCORED, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null }} />);
    expect(screen.queryByText(/Likely generator/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Vocals:/)).not.toBeInTheDocument();
    expect(screen.queryByText(/based on the first/)).not.toBeInTheDocument();
  });

  it.each([
    ["Inconclusive", "AI detection: inconclusive. The detector wasn't confident enough to give a number."],
    ["NotScanned", "AI detection: not scanned yet."],
    ["Hidden", "AI detection: the score for this track is under review."],
  ] as const)("shows the %s state with no number and the Help link", (state, text) => {
    render(<AiDetectionPanel detection={{ ...EMPTY, state }} />);
    expect(screen.getByText(text)).toBeInTheDocument();
    expect(screen.queryByRole("meter")).not.toBeInTheDocument();
    expect(screen.queryByText(/% AI involvement/)).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "What this means" })).toBeInTheDocument();
  });

  it("carries the tour target in every state", () => {
    const { container } = render(<AiDetectionPanel detection={EMPTY} />);
    expect(container.querySelector('[data-tour="listener-ai-score"]')).not.toBeNull();
  });
});

describe("DeclaredPart (AI detection P5.2)", () => {
  it("no longer disclaims AI detection (the old sentence is gone)", () => {
    render(<DeclaredPart headingId="d" provenance={{ generatorName: "Suno", generatorVersion: "v5", vocalsMode: "Instrumental", humanEditing: [], disclosureText: null, summary: "s", parts: v1Parts("Instrumental"), classification: "FullyAi" }} />);
    expect(screen.getByRole("heading", { name: "Declared by the creator" })).toBeInTheDocument();
    expect(screen.queryByText(/does not run AI\s+detection/)).not.toBeInTheDocument();
  });
});

describe("CreatorAiDetectionPanel (AI detection P5.3)", () => {
  it("shows loading first", () => {
    server.use(http.get(`${API}/creator/tracks/t1/ai-detection`, async () => { await delay("infinite"); return HttpResponse.json(CREATOR); }));
    renderCreator();
    expect(screen.getByRole("status")).toHaveTextContent(/loading the ai detection result/i);
  });

  it("shows an error with Try again", async () => {
    server.use(http.get(`${API}/creator/tracks/t1/ai-detection`, () => HttpResponse.json({ message: "boom" }, { status: 500 })));
    renderCreator();
    expect(await screen.findByText("The AI detection result could not be loaded.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Try again" })).toBeInTheDocument();
  });

  it("shows the empty state before any scan", async () => {
    creator = { ...CREATOR, public: EMPTY, latestStatus: null, hasCompletedScan: false, probabilityAi: null, confidence: null, nextRescanDue: null };
    renderCreator();
    expect(await screen.findByText("Not scanned yet: scans run within minutes of upload when detection is configured.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /ask for a review/i })).toHaveAttribute("aria-disabled", "true");
    expect(screen.getByText("You can ask for a review once the track has been scanned.")).toBeInTheDocument();
  });

  it("shows declared beside detected, the raw figures, the next rescan and the public note", async () => {
    renderCreator();
    expect(await screen.findByText("75% AI involvement")).toBeInTheDocument();
    expect(screen.getByText(/Suno, ai-generated vocals/i)).toBeInTheDocument();
    expect(screen.getByText("Suno, vocals 92% AI")).toBeInTheDocument();
    expect(screen.getByText("Detector certainty that the track is AI")).toBeInTheDocument();
    expect(screen.getByText("97%")).toBeInTheDocument();
    expect(screen.getByText("Detector confidence")).toBeInTheDocument();
    expect(screen.getByText("92%")).toBeInTheDocument();
    expect(screen.getByText(/Next automatic rescan:/)).toBeInTheDocument();
    expect(screen.getByText("This score is public on your track page.")).toBeInTheDocument();
  });

  it("says when an admin hid the score, and a queued rescan", async () => {
    creator = { ...CREATOR, hiddenByAdmin: true, latestStatus: "Pending", listenerState: "Hidden" };
    renderCreator();
    expect(await screen.findByText("An admin hid this score from your public page while it's reviewed.")).toBeInTheDocument();
    expect(screen.getByText("Scan queued")).toBeInTheDocument();
    // PD70: the hidden line says it; no "This score is public" beside it.
    expect(screen.queryByText("This score is public on your track page.")).not.toBeInTheDocument();
  });

  it.each([
    ["UnderReview", `Listeners see "Detection under review." while an admin checks this scan.`],
    ["Reviewed", `Listeners see "Reviewed: the creator's declaration stands."`],
    ["Inconclusive", "This score is public on your track page."],
    ["NotScanned", "This score is public on your track page."],
  ] as const)("PD70: when listeners get %s, says what they see, and keeps the full figures", async (listenerState, line) => {
    creator = { ...CREATOR, listenerState };
    renderCreator();
    expect(await screen.findByText(line)).toBeInTheDocument();
    expect(screen.getByText("75% AI involvement")).toBeInTheDocument();
    if (listenerState === "UnderReview" || listenerState === "Reviewed")
      expect(screen.queryByText("This score is public on your track page.")).not.toBeInTheDocument();
  });

  it("explains a failed scan in plain words", async () => {
    creator = { ...CREATOR, latestStatus: "Failed", latestFailureCode: "too_short" };
    renderCreator();
    expect(await screen.findByText("Scan failed: the audio is shorter than 10 seconds.")).toBeInTheDocument();
  });

  it("asks before requesting a review: cancel sends nothing, confirm sends it and announces the result", async () => {
    renderCreator();
    const ask = await screen.findByRole("button", { name: "Ask for a review" });
    await userEvent.click(ask);
    const dialog = await screen.findByRole("alertdialog", { name: "Ask an admin to review this AI scan?" });
    expect(within(dialog).getByText(/Your public page keeps showing the current score until then\./)).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(reviewRequests).toBe(0);

    await userEvent.click(screen.getByRole("button", { name: "Ask for a review" }));
    await userEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Ask for a review" }));
    expect(await screen.findByText("Request sent. An admin will look at the new scan.")).toBeInTheDocument();
    expect(reviewRequests).toBe(1);
    expect(await screen.findByText("A review is already open for this track.")).toBeInTheDocument();
  });
});
