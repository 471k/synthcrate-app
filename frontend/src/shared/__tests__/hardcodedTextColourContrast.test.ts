import { describe, it, expect } from "vitest";
import tailwindTheme from "tailwindcss/theme.css?raw";
import indexCss from "../../index.css?raw";
import { contrast, over, parseColour, parseCssBlocks, parseTailwindPalette, type Rgb } from "@/test/contrast";

// Guard (accessibility cleanup, 2026-11-04; on the dark palette since D63): stop hard-coded colour text from
// regrowing below WCAG AA. Status text belongs on the semantic tokens (text-success-text / -warning-text /
// -destructive-text / -info-text); this test re-measures every hard-coded one that is left, on every build.
//
// What it checks: every Tailwind palette text class in non-test source under src/ (hover:/group-hover: states
// included). The site is dark for everyone (PD162), so a `dark:` class always applies: where a line has both
// `text-red-700` and `dark:text-red-400`, the second is what paints and the first is ignored; the same goes for
// backgrounds. Each class is measured against what it sits on:
//   • a palette background on the same line (e.g. `bg-green-500/10 text-…`), composited over the page, or
//   • the page's own surfaces: canvas, card and popover, read from index.css.
// It must reach 4.5:1 — the WCAG text bar, which is also comfortably above the 3:1 bar for
// meaningful icons. The worst background wins.
//
// Two ways out, both deliberate:
//   1. `aria-hidden="true"` on the same line: a purely decorative element, the meaning carried
//      by adjacent text (e.g. the large tick above "Payment received"). WCAG sets no contrast
//      requirement for decoration. Making it explicit in the markup is the point.
//   2. ALLOWED below, entry by entry, with the reason. Keep it short.

const palette = parseTailwindPalette(tailwindTheme);
const blocks = parseCssBlocks(indexCss);
const themeBlock = blocks.find((b) => b.path.length === 1 && b.path[0] === "@theme");

function must(value: string | undefined, what: string): string {
  if (value === undefined) throw new Error(`index.css: ${what} not found`);
  return value;
}

const PAGES: Record<string, Rgb> = Object.fromEntries(["background", "card", "popover"].map((name) =>
  [name, parseColour(must(themeBlock?.decls.get(`--color-${name}`), `@theme --color-${name}`))]));

const ALLOWED: { file: string; classes: string[]; reason: string }[] = [
  ...[
    "features/promo-codes/components/PromoCodeCard.tsx",
    "features/promo-codes/components/PromoCodeDetailPage.tsx",
  ].map((file) => ({
    file,
    classes: ["text-blue-600", "text-purple-600"],
    reason: "Icon-only round badge ($ or %) beside the rule's name; the type is spelled out as text " +
      "next to it (\"Fixed\" / \"Percent\"), and the glyph is aria-hidden. Decorative.",
  })),
];

const TEXT_RE = /(?<![\w-])((?:[a-z0-9-]+:)*)text-([a-z]+-\d{2,3})(?:\/(\d+))?(?![\w-])/g;
const BG_RE = /(?<![\w-])((?:[a-z0-9-]+:)*)bg-([a-z]+-\d{2,3})(?:\/(\d+))?(?![\w-])/g;

type Finding = { where: string; cls: string; ratio: number; on: string };

const variantsOf = (prefix: string) => prefix.split(":").filter(Boolean);
/** Drops each class whose `dark:` twin (same other variants) is on the same line: the twin is what paints. */
function painted(matches: RegExpMatchArray[]): RegExpMatchArray[] {
  const state = (m: RegExpMatchArray) => variantsOf(m[1]).filter((v) => v !== "dark").join(":");
  const isDark = (m: RegExpMatchArray) => variantsOf(m[1]).includes("dark");
  return matches.filter((m) => isDark(m) || !matches.some((o) => isDark(o) && state(o) === state(m)));
}

/** Measures every palette text class that paints in `source`; returns the ones under 4.5:1. */
function measureSource(file: string, source: string): Finding[] {
  const findings: Finding[] = [];
  source.split(/\r?\n/).forEach((line, i) => {
    if (line.includes('aria-hidden="true"')) return;
    // Palette backgrounds that paint at rest on this line.
    const bgs: { name: string; rgb: Rgb; alpha: number }[] = [];
    for (const m of painted([...line.matchAll(BG_RE)])) {
      if (variantsOf(m[1]).some((v) => ["hover", "focus", "active", "group-hover"].includes(v))) continue;
      if (palette[m[2]]) bgs.push({ name: m[0], rgb: palette[m[2]], alpha: m[3] ? Number(m[3]) / 100 : 1 });
    }
    for (const m of painted([...line.matchAll(TEXT_RE)])) {
      const [cls, , name, alphaPct] = m;
      if (!palette[name]) continue;
      let worst: { ratio: number; on: string } = { ratio: Infinity, on: "" };
      for (const [pageName, page] of Object.entries(PAGES)) {
        const backdrops = bgs.length
          ? bgs.map((b) => ({ rgb: over(b.rgb, b.alpha, page), on: `${b.name} over ${pageName}` }))
          : [{ rgb: page, on: pageName }];
        for (const b of backdrops) {
          const fg = alphaPct ? over(palette[name], Number(alphaPct) / 100, b.rgb) : palette[name];
          const r = contrast(fg, b.rgb);
          if (r < worst.ratio) worst = { ratio: r, on: b.on };
        }
      }
      if (worst.ratio < 4.5) findings.push({ where: `${file}:${i + 1}`, cls, ...worst });
    }
  });
  return findings;
}

const sources = import.meta.glob<string>(
  ["/src/**/*.{ts,tsx}", "!/src/**/__tests__/**", "!/src/**/*.test.{ts,tsx}", "!/src/test/**"],
  { query: "?raw", import: "default", eager: true },
);

describe("hard-coded text colours meet WCAG AA", () => {
  const all = Object.entries(sources).flatMap(([path, src]) => measureSource(path.replace(/^\/src\//, ""), src));
  const isAllowed = (f: Finding) =>
    ALLOWED.some((a) => f.where.startsWith(`${a.file}:`) && a.classes.includes(f.cls.replace(/^(?:[a-z0-9-]+:)+/, "")));

  it("reads the source tree and the Tailwind palette (guards against a vacuous pass)", () => {
    // The floor was 300 before the extraction (2026-11-25) removed the tattoo domain; the tree now holds
    // ~275 non-test source files. 200 still fails if the glob stops matching.
    expect(Object.keys(sources).length).toBeGreaterThan(200);
    expect(palette["green-600"]).toBeDefined();
    expect(Object.keys(palette).length).toBeGreaterThan(200);
  });

  it("has no palette text class under 4.5:1 outside the justified allow-list", () => {
    const offenders = all.filter((f) => !isAllowed(f))
      .map((f) => `${f.where}  ${f.cls}  ${f.ratio.toFixed(2)}:1 on ${f.on}`);
    expect(offenders, "Use a semantic token (text-success-text, text-warning-text, text-destructive-text, " +
      "text-info-text) or a measured lighter shade; mark purely decorative elements aria-hidden=\"true\"; " +
      "only then consider ALLOWED.\n" + offenders.join("\n")).toEqual([]);
  });

  it("has no stale allow-list entries", () => {
    for (const a of ALLOWED) {
      for (const cls of a.classes) {
        expect(all.some((f) => f.where.startsWith(`${a.file}:`) && f.cls === cls), `${a.file} ${cls}`).toBe(true);
      }
    }
  });

  // D64: `text-destructive` is the red a button is filled with, 2.84:1 as text on this canvas. Words and icons in red are
  // `text-destructive-text`. Only a dormant module may still have it (left alone, PD128).
  const FILL_AS_TEXT = /(?<![\w-])(?:[a-z0-9-]+:)*text-destructive(?![\w-])/;
  const DORMANT = ["features/platform/components/PlatformReferralPage.tsx"];

  it("never writes in the red that fills a button", () => {
    const fill = must(themeBlock?.decls.get("--color-destructive"), "@theme --color-destructive");
    const text = must(themeBlock?.decls.get("--color-destructive-text"), "@theme --color-destructive-text");
    for (const [name, page] of Object.entries(PAGES)) {
      expect(contrast(parseColour(fill), page), name).toBeLessThan(4.5);
      expect(contrast(parseColour(text), page), name).toBeGreaterThanOrEqual(4.5);
    }
    const found = Object.entries(sources).filter(([, src]) => FILL_AS_TEXT.test(src)).map(([path]) => path.replace(/^\/src\//, ""));
    expect(found).toEqual(DORMANT);
    expect(FILL_AS_TEXT.test('"hover:text-destructive"')).toBe(true);
    expect(FILL_AS_TEXT.test('"text-destructive-text text-destructive-foreground"')).toBe(false);
  });

  it("would catch a regression: shades written for a white page fail, with or without a tint", () => {
    const sample = [
      '<p className="text-xs text-green-800">Paid</p>',
      '<span className="bg-amber-500/15 text-amber-800">Reviewing</span>',
      '<p className="text-xs text-violet-700">Info</p>',
      '<button className="text-red-400 hover:text-red-700">Delete</button>',
      '<span className="bg-amber-100 text-amber-300">Light tint, light text</span>',
      '<span className="text-red-400 dark:text-red-800">The dark twin is what paints</span>',
    ].join("\n");
    const caught = measureSource("sample.tsx", sample).map((f) => f.cls);
    expect(caught).toEqual(["text-green-800", "text-amber-800", "text-violet-700", "hover:text-red-700", "text-amber-300", "dark:text-red-800"]);
    // …and the replacements pass: tokens are not palette classes, and a `dark:` twin hides the light half.
    expect(measureSource("sample.tsx", '<span className="bg-green-500/10 text-success-text">Paid</span>')).toEqual([]);
    expect(measureSource("sample.tsx", '<span className="bg-purple-500/15 text-purple-700 dark:text-purple-300">x</span>')).toEqual([]);
    expect(measureSource("sample.tsx", '<CheckCircle aria-hidden="true" className="h-8 w-8 text-green-900" />')).toEqual([]);
  });
});
