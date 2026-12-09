import { describe, expect, it } from "vitest";
import { COVER_GRADIENTS, coverGradientClass, coverGradientIndex, hashKey } from "../coverPlaceholder";

describe("coverPlaceholder (D53, L6)", () => {
  it("gives the same key the same pair, every time", () => {
    const key = "night-drive-ep";
    expect(coverGradientClass(key)).toBe(coverGradientClass(key));
    expect(hashKey("3f2504e0-4f89-11d3-9a0c-0305e82c3301")).toBe(hashKey("3f2504e0-4f89-11d3-9a0c-0305e82c3301"));
  });

  it("is a known, stable value (the hash never changes between releases of the app)", () => {
    expect(hashKey("")).toBe(0x811c9dc5);
    expect(hashKey("a")).toBe(0xe40c292c);
  });

  it("spreads different keys over all eight pairs", () => {
    const counts = new Array<number>(COVER_GRADIENTS.length).fill(0);
    for (let i = 0; i < 400; i++) counts[coverGradientIndex(`release-${i}`)]++;
    expect(counts.every((n) => n > 0)).toBe(true);
    // No pair takes more than twice its fair share of 50.
    expect(Math.max(...counts)).toBeLessThan(100);
  });

  it("uses the first pair when there is no key", () => {
    expect(coverGradientIndex(undefined)).toBe(0);
    expect(coverGradientIndex(null)).toBe(0);
    expect(coverGradientIndex("")).toBe(0);
  });

  it("names theme tokens only", () => {
    for (const cls of COVER_GRADIENTS) expect(cls).toMatch(/^from-cover-[1-8]-from to-cover-[1-8]-to$/);
  });
});
