import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { audioCostApi } from "@/features/platform/audioCostApi";
import { AudioCostPage } from "@/features/platform/components/AudioCostPage";
import { AudioCostBanner } from "@/features/platform/components/AudioCostBanner";

const API = "http://localhost/api/v1";
const RATES = {
  storageUsdPerGbMonth: 0.015, infrequentAccessUsdPerGbMonth: 0.01, infrequentAccessRetrievalUsdPerGb: 0.01, classAUsdPerMillion: 4.5,
  classBUsdPerMillion: 0.36, egressUsdPerGb: 0, freeStorageGbMonth: 10, freeClassA: 1000000, freeClassB: 10000000,
  ratesVerifiedOn: "2026-11-24", ratesSource: "https://developers.cloudflare.com/r2/pricing",
};
const ESTIMATE = {
  inputs: { trackCount: 1000 },
  lines: [{ item: "Standard storage", quantity: 61.2, unit: "GB-month", billableQuantity: 51.2, costUsd: 0.768, formula: "originals + renditions" }],
  totalUsd: 0.768, transcodingMinutes: 66.67, transcodingNote: "Assumption: the transcoder's real-time factor is not measured. Measure in staging.",
  rates: RATES,
};
const METERING = {
  totalStoredBytes: 14_000_000_000, originalBytes: 14_000_000_000, renditionBytes: 0, previewBytes: 0, tracksWithAudio: 2,
  topCreators: [{ artistId: "a1", creatorName: "Ana Kola", storedBytes: 14_000_000_000, tracks: 2 }],
  qualifiedPlaysThisMonth: 1200, estimatedBytesServedThisMonth: 1_382_400_000, servedNote: "Estimate: qualified plays × 1,920,000 bytes per preview × 0.6 listen fraction.",
  tracksWithPreview: 2, averagePreviewBytes: 1_920_000, averageFullTrackBytes: 3_360_000,
};

let estimateParams: URLSearchParams | null = null;
const server = setupServer(
  http.get(`${API}/platform/audio-cost/estimate`, ({ request }) => {
    estimateParams = new URL(request.url).searchParams;
    return HttpResponse.json(ESTIMATE);
  }),
  http.get(`${API}/platform/audio-cost/metering`, () => HttpResponse.json(METERING)),
  http.get(`${API}/platform/audio-cost/status`, () => HttpResponse.json({
    monthToDateEstimateUsd: 120, monthlyBudgetUsd: 100, alertThresholdPercent: 80, alert: true, computedAt: "2026-11-28T05:00:00Z",
  })),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); estimateParams = null; });
afterAll(() => server.close());

function renderWith(element: React.ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer, [audioCostApi.reducerPath]: audioCostApi.reducer },
    middleware: (gd) => gd().concat(audioCostApi.middleware),
  });
  render(<Provider store={store}><MemoryRouter>{element}</MemoryRouter></Provider>);
}

describe("AudioCostPage", () => {
  it("starts empty, then estimates a preset from the keyboard and labels it an estimate", async () => {
    const user = userEvent.setup();
    renderWith(<AudioCostPage />);
    expect(screen.getByText("No estimate yet")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Medium" }));
    expect(screen.getByLabelText("Tracks stored")).toHaveValue(25000);
    screen.getByRole("button", { name: "Estimate" }).focus();
    await user.keyboard("{Enter}");

    const table = await screen.findByRole("table", { name: /estimated monthly cost/i });
    expect(within(table).getByText("Standard storage")).toBeInTheDocument();
    expect(within(table).getByText(/total estimate per month/i)).toBeInTheDocument();
    expect(screen.getByText(/Transcoding: about 66\.67 minutes per month\. .*Measure in staging/)).toBeInTheDocument();
    expect(screen.getByText(/rate card \(verified 2026-11-24\)/i)).toBeInTheDocument();
    expect(estimateParams?.get("trackCount")).toBe("25000");
    expect(estimateParams?.get("renditionKbps")).toBe("128,320");
  });

  it("lets every input be typed into", async () => {
    const user = userEvent.setup();
    renderWith(<AudioCostPage />);
    const plays = screen.getByLabelText("Plays per month");
    await user.clear(plays);
    await user.type(plays, "42");
    expect(plays).toHaveValue(42);
    await user.click(screen.getByRole("button", { name: "Estimate" }));
    await screen.findByRole("table", { name: /estimated monthly cost/i });
    expect(estimateParams?.get("monthlyPlays")).toBe("42");
  });

  it("shows an error when the estimate fails", async () => {
    const user = userEvent.setup();
    renderWith(<AudioCostPage />);
    server.use(http.get(`${API}/platform/audio-cost/estimate`, () => HttpResponse.json({ message: "down" }, { status: 500 })));
    await user.click(screen.getByRole("button", { name: "Estimate" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/could not be calculated/i);
  });

  it("shows stored audio and the served estimate from real rows", async () => {
    renderWith(<AudioCostPage />);
    expect(await screen.findByText(/14 GB of audio across 2 tracks/)).toBeInTheDocument();
    expect(screen.getByText(/Estimate: qualified plays/)).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Ana Kola" })).toBeInTheDocument();
  });

  it("still renders against an API from before the preview fields (they are optional)", async () => {
    const older: Record<string, unknown> = { ...METERING };
    for (const k of ["tracksWithPreview", "averagePreviewBytes", "averageFullTrackBytes"]) delete older[k];
    server.use(http.get(`${API}/platform/audio-cost/metering`, () => HttpResponse.json(older)));
    renderWith(<AudioCostPage />);
    expect(await screen.findByText(/of previews served/)).toBeInTheDocument();
    expect(screen.queryByText(/Previews: .* tracks have one/)).not.toBeInTheDocument();
  });

  it("shows previews on their own line, apart from the full-track assumption (PD140)", async () => {
    renderWith(<AudioCostPage />);
    expect(await screen.findByText(/Previews: 2 tracks have one/)).toBeInTheDocument();
    expect(screen.getByText(/1\.92 MB each \(2 minutes at 128 kbps\)/)).toBeInTheDocument();
    expect(screen.getByText(/of previews served/)).toBeInTheDocument();
    expect(screen.getByText(/Full tracks: none are streamed yet\. The model assumes 3\.36 MB per full-track rendition/)).toBeInTheDocument();
  });
});

describe("AudioCostBanner", () => {
  it("appears only when a budget's threshold is crossed, and says it is an estimate", async () => {
    renderWith(<AudioCostBanner />);
    expect(await screen.findByText(/past 80% of the \$100\.00 budget \(an estimate\)/)).toBeInTheDocument();
  });

  it("stays hidden without an alert", async () => {
    server.use(http.get(`${API}/platform/audio-cost/status`, () => HttpResponse.json({
      monthToDateEstimateUsd: 3, monthlyBudgetUsd: null, alertThresholdPercent: 80, alert: false, computedAt: null,
    })));
    renderWith(<AudioCostBanner />);
    await new Promise((r) => setTimeout(r, 50));
    expect(screen.queryByRole("status")).toBeNull();
  });
});
