import type { PartOrigin } from "@/features/tracks/tracks.types";
import { PART_ORDER, type PartOrigins } from "@/features/tracks/provenanceParts";

/**
 * D58 (PD132, PD133): the five lines, one per part of a track in `PART_ORDER`. Pure helpers: the row code the API
 * sends (`partOrigins`), and the path data each line draws. Three cues carry a line's origin, never colour alone:
 * colour (`text-line-ai` / `text-line-person`), weight (AI thin, person heavy) and shape (AI straight, person
 * hand-drawn). AI-assisted alternates thin AI runs and heavy person runs; "None in this track" draws no line, only two
 * short ticks at its ends. Everything is deterministic: the hand-drawn wobble comes from a seeded noise function (the
 * track id and the part's index), never `Math.random`, so a track draws the same lines on every render and device.
 */

/** The letters of the row code: A = made by AI, S = AI-assisted, H = made by a person, N = none in this track. */
export type OriginCode = "A" | "S" | "H" | "N";

const CODE_TO_ORIGIN: Record<OriginCode, PartOrigin> = {
  A: "AiGenerated",
  S: "AiAssisted",
  H: "Human",
  N: "NotApplicable",
};

const ORIGIN_TO_CODE: Record<PartOrigin, OriginCode> = {
  AiGenerated: "A",
  AiAssisted: "S",
  Human: "H",
  NotApplicable: "N",
};

export const PART_ORIGINS_PATTERN = /^[ASHN]{5}$/;

export function originToCode(origin: PartOrigin): OriginCode {
  return ORIGIN_TO_CODE[origin];
}

export function codeToOrigin(code: OriginCode): PartOrigin {
  return CODE_TO_ORIGIN[code];
}

/** The five origins of a row code, or null when the code is missing or isn't five of A, S, H and N. */
export function parsePartOrigins(code: string | null | undefined): PartOrigins | null {
  if (typeof code !== "string" || !PART_ORIGINS_PATTERN.test(code)) return null;
  return Object.fromEntries(PART_ORDER.map((part, i) => [part, codeToOrigin(code[i] as OriginCode)])) as PartOrigins;
}

/**
 * Stroke widths in CSS px (the strokes don't scale with the drawing). PD135 (D59): the AI line is 1 px, on the pixel grid
 * (see `laneCentre`), so it renders at its colour instead of anti-aliased across two pixel rows; the person line is
 * 2.4 px, so the weight cue keeps its 2.4× ratio.
 */
export const THIN_STROKE = 1;
export const HEAVY_STROKE = 2.4;
/** No stroke is wider than this share of the lane pitch, so adjacent heavy lines never touch at a small pitch. */
export const STROKE_CAP = 0.52;
/** The hand-drawn wobble's largest offset from the lane's centre, as a share of the pitch. */
export const WOBBLE_SHARE = 0.18;

/** The kind of stroke: AI (thin, straight), person (heavy, hand-drawn), or the end ticks of a part that isn't there. */
export type StrokeKind = "ai" | "person" | "tick";

export interface LaneStroke {
  kind: StrokeKind;
  /** Path data in the lane's own coordinates: x from 0 to `width`, y from 0 to `pitch`. */
  d: string;
  strokeWidth: number;
}

/** A stroke width, capped so that two heavy lines a pitch apart keep a gap. */
export function strokeWidth(kind: StrokeKind, pitch: number): number {
  const base = kind === "person" ? HEAVY_STROKE : THIN_STROKE;
  return Math.min(base, STROKE_CAP * pitch);
}

/**
 * The largest wobble offset at a pitch: two adjacent hand-drawn lines, each at its widest offset toward the other, keep
 * at least 1 px between them (`pitch - 2 × amplitude - stroke ≥ 1`).
 */
export function wobbleAmplitude(pitch: number): number {
  return Math.min(WOBBLE_SHARE * pitch, Math.max(0, (pitch - strokeWidth("person", pitch)) / 2 - 0.5));
}

/** FNV-1a, 32 bit: a stable number for a track id. */
export function hashSeed(seed: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < seed.length; i++) {
    h ^= seed.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

/** Mulberry32: a small seeded generator of numbers in [0, 1). */
function seeded(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** The seed of one lane: the track's id and the part's index, so the five lines of a track differ. */
export function laneSeed(seed: string, index: number): number {
  return (hashSeed(seed) ^ Math.imul(index + 1, 0x9e3779b1)) >>> 0;
}

const r2 = (n: number) => Math.round(n * 100) / 100;

function straight(x0: number, x1: number, y: number): string {
  return `M${r2(x0)} ${r2(y)}H${r2(x1)}`;
}

/** A hand-drawn run from x0 to x1: points every few px, offset from the centre by the seeded noise, smoothed. */
function wobble(x0: number, x1: number, y: number, pitch: number, random: () => number): string {
  const amp = wobbleAmplitude(pitch);
  const step = Math.max(4, pitch);
  const count = Math.max(2, Math.round((x1 - x0) / step));
  const points: [number, number][] = [];
  for (let i = 0; i <= count; i++) {
    const x = x0 + ((x1 - x0) * i) / count;
    // The ends sit on the centre line, so runs of an AI-assisted line join up.
    const dy = i === 0 || i === count ? 0 : (random() * 2 - 1) * amp;
    points.push([x, y + dy]);
  }
  let d = `M${r2(points[0][0])} ${r2(points[0][1])}`;
  for (let i = 1; i < points.length - 1; i++) {
    const [x, py] = points[i];
    const [nx, ny] = points[i + 1];
    d += `Q${r2(x)} ${r2(py)} ${r2((x + nx) / 2)} ${r2((py + ny) / 2)}`;
  }
  const last = points[points.length - 1];
  return `${d}L${r2(last[0])} ${r2(last[1])}`;
}

/**
 * The y of a lane's centre line: on a half pixel, so a 1 px straight line fills exactly one pixel row (two device rows
 * at 2×) and renders at its colour. At `pitch / 2` an even pitch put the line on a pixel boundary, anti-aliased across
 * two rows at partial coverage (D58-C9, PD135). The lane's top sits on a whole pixel in every caller.
 */
export function laneCentre(pitch: number): number {
  return Math.floor(pitch / 2) + 0.5;
}

/** How many alternating runs an AI-assisted line has at a width: about one per 16 px, never fewer than two. */
export function assistedRuns(width: number): number {
  return Math.min(12, Math.max(2, Math.round(width / 16)));
}

/**
 * The strokes of one lane. A: one thin straight line. H: one heavy hand-drawn line. S: alternating runs, AI first.
 * N: no line, two short ticks at the ends.
 */
export function laneStrokes(origin: PartOrigin, seed: number, width: number, pitch: number): LaneStroke[] {
  const y = laneCentre(pitch);
  const random = seeded(seed);
  if (origin === "AiGenerated") {
    return [{ kind: "ai", d: straight(0, width, y), strokeWidth: strokeWidth("ai", pitch) }];
  }
  if (origin === "Human") {
    return [{ kind: "person", d: wobble(0, width, y, pitch, random), strokeWidth: strokeWidth("person", pitch) }];
  }
  if (origin === "AiAssisted") {
    const runs = assistedRuns(width);
    return Array.from({ length: runs }, (_, i): LaneStroke => {
      const x0 = (width * i) / runs;
      const x1 = (width * (i + 1)) / runs;
      return i % 2 === 0
        ? { kind: "ai", d: straight(x0, x1, y), strokeWidth: strokeWidth("ai", pitch) }
        : { kind: "person", d: wobble(x0, x1, y, pitch, random), strokeWidth: strokeWidth("person", pitch) };
    });
  }
  const half = pitch * 0.25;
  const inset = 0.5;
  return [
    { kind: "tick", d: `M${r2(inset)} ${r2(y - half)}V${r2(y + half)}`, strokeWidth: strokeWidth("tick", pitch) },
    { kind: "tick", d: `M${r2(width - inset)} ${r2(y - half)}V${r2(y + half)}`, strokeWidth: strokeWidth("tick", pitch) },
  ];
}

/** One lane's path data, all its strokes joined: the same input always gives the same string. */
export function linePath(origin: PartOrigin, seed: number, width: number, pitch: number): string {
  return laneStrokes(origin, seed, width, pitch).map((s) => s.d).join("");
}
