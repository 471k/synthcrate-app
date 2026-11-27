import { describe, it, expect } from "vitest";
import { listenerTourSteps } from "../tours/listenerTour";
import { labelManagerTourSteps } from "../tours/labelManagerTour";

// The listener's menu is Discover, Charts (risk-areas P4) and their account: the tour is Discover, Charts, then Help.
describe("listenerTourSteps", () => {
  it("starts at Discover, the listener's home, visits Charts, and ends on Help", () => {
    expect(listenerTourSteps.map((s) => s.targetSelector))
      .toEqual(['[data-tour="listener-discover-nav"]', '[data-tour="listener-charts-nav"]', '[data-tour="listener-help-button"]']);
  });
});

describe("labelManagerTourSteps", () => {
  it("is a stub with no steps while the role is dormant", () => {
    expect(labelManagerTourSteps).toEqual([]);
  });
});
