import { describe, it, expect } from "vitest";
import {
  HEAVY_STROKE,
  STROKE_CAP,
  THIN_STROKE,
  assistedRuns,
  codeToOrigin,
  laneCentre,
  laneSeed,
  laneStrokes,
  linePath,
  originToCode,
  parsePartOrigins,
  strokeWidth,
  wobbleAmplitude,
  type OriginCode,
} from "@/features/tracks/components/provenanceLinePaths";
import { ORIGIN_ORDER } from "@/features/tracks/provenanceParts";
import type { PartOrigin } from "@/features/tracks/tracks.types";

/** The pitches the five lines are drawn at: list column, stacked row strip, track page and form lanes, key swatch. */
const PITCHES = [8, 7, 12];

/** The y values of a path's points (every number after the first of each M/H/V/Q/L pair is a y, except after H). */
function yValues(d: string): number[] {
  const ys: number[] = [];
  for (const m of d.matchAll(/([MLQV])([^MHLQV]+)/g)) {
    const nums = m[2].trim().split(/[\s,]+/).map(Number);
    if (m[1] === "V") ys.push(...nums);
    else for (let i = 1; i < nums.length; i += 2) ys.push(nums[i]);
  }
  return ys;
}

describe("parsePartOrigins (D58 PD132)", () => {
  it("reads five letters in PART_ORDER", () => {
    expect(parsePartOrigins("AHSNH")).toEqual({
      Composition: "AiGenerated",
      Lyrics: "Human",
      Vocals: "AiAssisted",
      Instrumentation: "NotApplicable",
      PostProduction: "Human",
    });
  });

  it("is null for a missing code, a wrong length or wrong letters", () => {
    for (const code of [null, undefined, "", "AAH", "AAAAAA", "XXXXX", "aaaaa", "AAAA ", " AAAA"]) {
      expect(parsePartOrigins(code)).toBeNull();
    }
  });

  it("maps each origin to its letter and back", () => {
    const codes: Record<PartOrigin, OriginCode> = { AiGenerated: "A", AiAssisted: "S", Human: "H", NotApplicable: "N" };
    for (const origin of ORIGIN_ORDER) {
      expect(originToCode(origin)).toBe(codes[origin]);
      expect(codeToOrigin(originToCode(origin))).toBe(origin);
    }
  });
});

describe("linePath and laneStrokes (D58 PD133)", () => {
  it("is deterministic: the same input gives the same string", () => {
    for (const origin of ORIGIN_ORDER) {
      const seed = laneSeed("4b8f1c2e-track", 2);
      expect(linePath(origin, seed, 96, 8)).toBe(linePath(origin, seed, 96, 8));
    }
  });

  it("draws a person's line differently for another track or another part, and an AI line the same", () => {
    const a = linePath("Human", laneSeed("track-a", 0), 96, 8);
    expect(linePath("Human", laneSeed("track-b", 0), 96, 8)).not.toBe(a);
    expect(linePath("Human", laneSeed("track-a", 1), 96, 8)).not.toBe(a);
    expect(linePath("AiGenerated", laneSeed("track-a", 0), 96, 8)).toBe(linePath("AiGenerated", laneSeed("track-b", 3), 96, 8));
  });

  it("draws AI as one thin straight line and a person as one heavy hand-drawn line", () => {
    const [ai] = laneStrokes("AiGenerated", 1, 96, 8);
    expect(laneStrokes("AiGenerated", 1, 96, 8)).toHaveLength(1);
    expect(ai).toMatchObject({ kind: "ai", strokeWidth: THIN_STROKE });
    expect(new Set(yValues(ai.d))).toEqual(new Set([laneCentre(8)]));

    const person = laneStrokes("Human", 1, 96, 8);
    expect(person).toHaveLength(1);
    expect(person[0]).toMatchObject({ kind: "person", strokeWidth: HEAVY_STROKE });
    expect(person[0].d).toContain("Q");
    expect(new Set(yValues(person[0].d)).size).toBeGreaterThan(1);
  });

  it("alternates thin AI and heavy person runs for AI-assisted, starting with AI, end to end", () => {
    for (const width of [24, 96, 160]) {
      const strokes = laneStrokes("AiAssisted", 7, width, 8);
      expect(strokes).toHaveLength(assistedRuns(width));
      expect(strokes.length).toBeGreaterThanOrEqual(2);
      strokes.forEach((s, i) => expect(s.kind).toBe(i % 2 === 0 ? "ai" : "person"));
      expect(new Set(strokes.map((s) => s.kind))).toEqual(new Set(["ai", "person"]));
      expect(strokes[0].d.startsWith("M0 ")).toBe(true);
      expect(strokes[strokes.length - 1].d).toMatch(new RegExp(`[HL]${width}( ${laneCentre(8)})?$`));
    }
  });

  it("draws no line for a part that isn't there, only two short ticks at its ends", () => {
    const strokes = laneStrokes("NotApplicable", 1, 96, 8);
    expect(strokes.map((s) => s.kind)).toEqual(["tick", "tick"]);
    for (const s of strokes) {
      expect(s.d).toMatch(/^M[\d.]+ [\d.]+V[\d.]+$/);
      const [, y0, y1] = s.d.match(/^M[\d.]+ ([\d.]+)V([\d.]+)$/)!.map(Number);
      expect(y1 - y0).toBeLessThanOrEqual(4);
    }
    expect(strokes[0].d.startsWith("M0.5 ")).toBe(true);
    expect(strokes[1].d.startsWith("M95.5 ")).toBe(true);
  });

  it("caps every stroke at 0.52 of the pitch and keeps a gap between two heavy hand-drawn lines", () => {
    for (const pitch of [...PITCHES, 2, 3]) {
      for (const origin of ORIGIN_ORDER) {
        for (const s of laneStrokes(origin, 3, 96, pitch)) expect(s.strokeWidth).toBeLessThanOrEqual(STROKE_CAP * pitch);
      }
      // Each heavy line reaches at most amplitude + half its stroke from its centre; two of them, a pitch apart, don't touch.
      const reach = wobbleAmplitude(pitch) + strokeWidth("person", pitch) / 2;
      expect(2 * reach).toBeLessThan(pitch);
    }
  });

  it("keeps a hand-drawn line inside its wobble amplitude at every pitch", () => {
    for (const pitch of PITCHES) {
      for (let seed = 0; seed < 50; seed++) {
        for (const y of yValues(linePath("Human", seed, 96, pitch))) {
          expect(Math.abs(y - laneCentre(pitch))).toBeLessThanOrEqual(wobbleAmplitude(pitch) + 0.01);
        }
      }
    }
  });

  it("never calls Math.random", () => {
    const original = Math.random;
    Math.random = () => { throw new Error("Math.random used"); };
    try {
      for (const origin of ORIGIN_ORDER) expect(() => linePath(origin, 5, 96, 8)).not.toThrow();
    } finally {
      Math.random = original;
    }
  });
});

describe("five-lines weights (D59 PD135)", () => {
  it("draws AI 1 px and a person 2.4 px at the row pitch, the 2.4x weight cue", () => {
    expect(THIN_STROKE).toBe(1);
    expect(HEAVY_STROKE).toBe(2.4);
    expect(strokeWidth("ai", 8)).toBe(1);
    expect(strokeWidth("person", 8)).toBe(2.4);
    expect(strokeWidth("tick", 8)).toBe(1);
  });

  it("still caps a stroke at 0.52 of a small pitch", () => {
    expect(strokeWidth("person", 4)).toBeCloseTo(0.52 * 4, 10);
    expect(strokeWidth("ai", 1)).toBeCloseTo(0.52, 10);
  });

  it("centres a lane on a half pixel, so a 1 px line fills one pixel row", () => {
    expect(laneCentre(8)).toBe(4.5);
    expect(laneCentre(7)).toBe(3.5);
    expect(laneCentre(12)).toBe(6.5);
    for (const pitch of [...PITCHES, 2, 3, 5, 6]) expect(laneCentre(pitch) % 1).toBe(0.5);
  });

  it("draws every AI stroke, and the end ticks, on the lane centre at every pitch in use", () => {
    for (const pitch of PITCHES) {
      for (const origin of ["AiGenerated", "AiAssisted"] as const) {
        for (const s of laneStrokes(origin, 11, 96, pitch).filter((x) => x.kind === "ai")) {
          expect(new Set(yValues(s.d))).toEqual(new Set([laneCentre(pitch)]));
        }
      }
      for (const s of laneStrokes("NotApplicable", 11, 96, pitch)) {
        const [y0, y1] = yValues(s.d);
        expect((y0 + y1) / 2).toBeCloseTo(laneCentre(pitch), 10);
      }
    }
  });

  it("keeps at least 1.5 px between two adjacent heavy hand-drawn lines at pitches 7, 8 and 12", () => {
    for (const pitch of PITCHES) {
      expect(pitch - 2 * (wobbleAmplitude(pitch) + HEAVY_STROKE / 2)).toBeGreaterThanOrEqual(1.5);
    }
  });
});

