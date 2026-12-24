/**
 * Prints the WCAG contrast ratio of the main design-token pairs and exits non-zero if one is below its minimum.
 * Run from frontend/ with `node scripts/check-contrast.ts` (Node 22.6+ runs .ts files directly, no build step).
 *
 * The values are read from src/index.css's @theme, so there is no copy to keep in sync. The gate is
 * src/layouts/__tests__/pressingTheme.test.ts, which checks every pair on every surface; this is the quick table.
 */
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "..", "src", "index.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const theme = /@theme\s*\{([\s\S]*?)\n\}/.exec(css)?.[1] ?? "";

function luminance(token: string): number {
  const hex = new RegExp(`--color-${token}:\\s*#([0-9a-f]{6});`, "i").exec(theme)?.[1];
  if (!hex) throw new Error(`index.css @theme: --color-${token} is not a #RRGGBB value`);
  const [r, g, b] = [0, 2, 4].map((i) => {
    const s = parseInt(hex.slice(i, i + 2), 16) / 255;
    return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function ratio(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

const SURFACES = ["background", "card", "popover", "muted", "accent", "well"];
const TEXT = ["foreground", "muted-foreground", "link", "destructive-text", "success-text", "warning-text", "info-text"];
const EDGES = ["border", "input", "ring", "primary", "line-ai", "line-person"];
const checks = [
  ...TEXT.flatMap((t) => SURFACES.map((s) => ({ pair: `${t} / ${s}`, ratio: ratio(t, s), minimum: 4.5 }))),
  ...EDGES.flatMap((t) => SURFACES.map((s) => ({ pair: `${t} / ${s}`, ratio: ratio(t, s), minimum: 3 }))),
  { pair: "primary-foreground / primary", ratio: ratio("primary-foreground", "primary"), minimum: 4.5 },
  { pair: "primary-foreground / primary-hover", ratio: ratio("primary-foreground", "primary-hover"), minimum: 4.5 },
  { pair: "destructive-foreground / destructive", ratio: ratio("destructive-foreground", "destructive"), minimum: 4.5 },
];

for (const c of checks) {
  console.log(`${c.pair.padEnd(38)}  ${c.ratio.toFixed(2).padStart(5)}:1  min ${c.minimum}:1  ${c.ratio >= c.minimum ? "PASS" : "FAIL"}`);
}
const failed = checks.filter((c) => c.ratio < c.minimum).length;
console.log(`\n${checks.length} pairs, ${failed} below the minimum.`);
if (failed > 0) process.exit(1);
