import { describe, it, expect } from "vitest";
import { foldHelpStep, HEADER_MORE_TOUR_ID } from "../tours/headerFold";
import { listenerTourSteps } from "../tours/listenerTour";
import { creatorTourSteps } from "../tours/creatorTour";
import { adminTourSteps } from "../tours/adminTour";

const MORE = `[data-tour="${HEADER_MORE_TOUR_ID}"]`;

describe("foldHelpStep (S05: the tour when the header folds)", () => {
  it.each([
    ["creator", creatorTourSteps],
    ["listener", listenerTourSteps],
    ["admin", adminTourSteps],
  ] as const)("%s: the Help step points at the Help button with room, and at More when folded", (role, steps) => {
    const help = `[data-tour="${role}-help-button"]`;
    expect(steps.some((s) => s.targetSelector === help)).toBe(true);

    expect(foldHelpStep(steps, false)).toEqual(steps);

    const folded = foldHelpStep(steps, true);
    expect(folded).toHaveLength(steps.length);
    expect(folded.some((s) => s.targetSelector === help)).toBe(false);
    const moved = folded.find((s) => s.targetSelector === MORE);
    expect(moved?.body).toMatch(/^Help is under More\./);
  });

  // The label-manager tour is a stub with no steps (extraction P5), so this runs on the creator tour.
  it("moves only the Help step: every other step is the same object, in the same place", () => {
    const folded = foldHelpStep(creatorTourSteps, true);
    creatorTourSteps.forEach((step, i) => {
      if (step.targetSelector !== '[data-tour="creator-help-button"]') expect(folded[i]).toBe(step);
    });
  });

  it("leaves an empty tour empty (the label-manager stub)", () => {
    expect(foldHelpStep([], true)).toEqual([]);
  });
});
