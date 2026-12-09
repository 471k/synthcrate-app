import { describe, it, expect } from "vitest";
import { listenerTourSteps } from "../tours/listenerTour";
import { labelManagerTourSteps } from "../tours/labelManagerTour";

// The listener's menu is Discover, Charts (risk-areas P4) and their account; P5 adds the report button on track pages,
// and AI detection P5 the AI score panel on track pages.
describe("listenerTourSteps", () => {
  it("starts at Discover, the listener's home, visits Search (D53), Charts, the report button and the AI score, and ends on Help", () => {
    expect(listenerTourSteps.map((s) => s.targetSelector)).toEqual([
      '[data-tour="listener-discover-nav"]', '[data-tour="public-search"]', '[data-tour="listener-charts-nav"]',
      '[data-tour="listener-report-button"]', '[data-tour="listener-ai-score"]', '[data-tour="listener-help-button"]',
    ]);
  });
});

describe("labelManagerTourSteps", () => {
  it("is a stub with no steps while the role is dormant", () => {
    expect(labelManagerTourSteps).toEqual([]);
  });
});
