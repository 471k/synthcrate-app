import { describe, it, expect } from "vitest";
import { listenerTourSteps } from "../tours/listenerTour";
import { labelManagerTourSteps } from "../tours/labelManagerTour";

// The listener's menu is Discover, Charts (risk-areas P4) and their account; P5 adds the report button on track pages,
// and AI detection P5 the AI score panel on track pages.
describe("listenerTourSteps", () => {
  it("starts at Discover, the listener's home, visits Search (D53), Charts, a play button (D60), the report button, the five lines (D58) and the AI score, and ends on Help", () => {
    expect(listenerTourSteps.map((s) => s.targetSelector)).toEqual([
      '[data-tour="listener-discover-nav"]', '[data-tour="public-search"]', '[data-tour="listener-charts-nav"]',
      '[data-tour="listener-play-button"]', '[data-tour="listener-report-button"]', '[data-tour="listener-provenance-lines"]', '[data-tour="listener-ai-score"]',
      '[data-tour="listener-help-button"]',
    ]);
  });

  it("explains the five lines on a track page, before AI detection (D58)", () => {
    const step = listenerTourSteps.find((s) => s.targetSelector === '[data-tour="listener-provenance-lines"]')!;
    expect(step.title).toBe("How it was made");
    expect(step.body).toBe("Each line is one part of the track. Thin and straight is AI, heavy and hand-drawn is a person, a mix is AI-assisted, no line means that part isn't in the track.");
  });
});

describe("labelManagerTourSteps", () => {
  it("is a stub with no steps while the role is dormant", () => {
    expect(labelManagerTourSteps).toEqual([]);
  });
});
