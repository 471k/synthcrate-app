import { describe, it, expect } from "vitest";
// `?raw` (declared by vite/client) returns the stylesheet's source text, untransformed.
import indexCss from "../../index.css?raw";
import indexHtml from "../../../index.html?raw";
import manifestRaw from "../../../public/manifest.json?raw";
import { contrast, hexToRgb, over, parseCssBlocks, type Rgb } from "@/test/contrast";

// Contract and contrast tests for the Pressing palette (D63, PD161, PD162): one dark set of values, on :root, for every
// page and every visitor. jsdom can't resolve the cascade, so the painted colours are asserted in a real browser
// (e2e/dark-only.spec.ts and accessibility.spec.ts). This file recomputes the WCAG ratio of every pair from the hex values
// in the stylesheet itself, so a later edit to a token can't silently drop a pair below AA.

const src = indexCss.replace(/\/\*[\s\S]*?\*\//g, "");
const blocks = parseCssBlocks(indexCss);
const themes = blocks.filter((b) => b.path[b.path.length - 1] === "@theme");
const theme = themes[0]?.decls ?? new Map<string, string>();

function c(token: string): Rgb {
  const value = theme.get(token);
  if (value === undefined) throw new Error(`index.css: ${token} not found in @theme`);
  return hexToRgb(value);
}

/** Every surface text and controls sit on. */
const SURFACES = ["--color-background", "--color-card", "--color-popover", "--color-muted", "--color-accent", "--color-well"];
const TEXT = 4.5;
const NON_TEXT = 3;

describe("the Pressing palette (index.css)", () => {
  it("is declared once: one top-level @theme, and no colour token is set again anywhere else", () => {
    expect(themes).toHaveLength(1);
    expect(themes[0].path).toEqual(["@theme"]);
    const again = blocks.filter((b) => b !== themes[0]).flatMap((b) =>
      [...b.decls.keys()].filter((k) => k.startsWith("--color-")).map((k) => `${b.path.join(" › ")} ${k}`));
    expect(again).toEqual([]);
  });

  it("follows no device setting and has no scope: dark for everyone (PD162)", () => {
    expect(src).not.toMatch(/prefers-color-scheme/);
    expect(src).not.toMatch(/data-theme/);
    expect(blocks.find((b) => b.path.length === 1 && b.path[0] === ":root" && b.decls.has("color-scheme"))?.decls.get("color-scheme")).toBe("dark");
    // A `dark:` class always applies, whatever the device asks for.
    expect(src).toContain("@custom-variant dark (&:where(*));");
  });

  it("holds the values Phi approved", () => {
    const approved: Record<string, string> = {
      "--color-background": "#131314", "--color-foreground": "#F1F1F2",
      "--color-card": "#1A1A1B", "--color-card-foreground": "#F1F1F2",
      "--color-popover": "#202022", "--color-popover-foreground": "#F1F1F2",
      "--color-primary": "#6CFF3A", "--color-primary-foreground": "#0E1F07", "--color-primary-hover": "#8CFF62",
      "--color-secondary": "#2A2A2C", "--color-secondary-foreground": "#F1F1F2",
      "--color-muted": "#2A2A2C", "--color-muted-foreground": "#A9A9AD",
      "--color-accent": "#303033", "--color-accent-foreground": "#F1F1F2",
      "--color-destructive": "#B3261E", "--color-destructive-foreground": "#FFFFFF", "--color-destructive-text": "#FF9A8F",
      "--color-border": "#838388", "--color-input": "#838388", "--color-ring": "#F1F1F2", "--color-link": "#B4FF93",
      "--color-rule": "#363638", "--color-success-text": "#6CFF3A", "--color-warning-text": "#EBCB8C",
      "--color-info-text": "#8CC4FF", "--color-well": "#0A0A0A",
      "--color-line-ai": "#5AA9FF", "--color-line-person": "#FF8A4D",
    };
    for (const [token, value] of Object.entries(approved)) expect(theme.get(token), token).toBe(value);
    for (let i = 1; i <= 8; i++) for (const end of ["from", "to"]) expect(theme.has(`--color-cover-${i}-${end}`)).toBe(true);
  });

  it("paints the first frame dark, before React: the document and the installed app say the canvas colour", () => {
    expect(indexHtml).toContain('<meta name="color-scheme" content="dark" />');
    expect(indexHtml).toContain('<meta name="theme-color" content="#131314" />');
    const manifest = JSON.parse(manifestRaw) as { background_color: string; theme_color: string };
    expect(manifest.background_color).toBe("#131314");
    expect(manifest.theme_color).toBe("#131314");
  });

  it.each(SURFACES)("text on %s: at least 4.5:1", (surface) => {
    for (const token of ["--color-foreground", "--color-card-foreground", "--color-popover-foreground", "--color-secondary-foreground",
      "--color-accent-foreground", "--color-muted-foreground", "--color-link", "--color-destructive-text", "--color-success-text",
      "--color-warning-text", "--color-info-text"]) {
      expect(contrast(c(token), c(surface)), `${token} on ${surface}`).toBeGreaterThanOrEqual(TEXT);
    }
  });

  it.each(SURFACES)("control edges, the focus ring, the accent as a mark and the five lines on %s: at least 3:1", (surface) => {
    for (const token of ["--color-border", "--color-input", "--color-ring", "--color-primary", "--color-line-ai", "--color-line-person"]) {
      expect(contrast(c(token), c(surface)), `${token} on ${surface}`).toBeGreaterThanOrEqual(NON_TEXT);
    }
  });

  it("the dark ink on the green, on its hover, and at 90% and 80% opacity over every surface: at least 4.5:1", () => {
    const ink = c("--color-primary-foreground");
    expect(contrast(ink, c("--color-primary"))).toBeGreaterThanOrEqual(TEXT);
    expect(contrast(ink, c("--color-primary-hover"))).toBeGreaterThanOrEqual(TEXT);
    for (const alpha of [0.9, 0.8]) for (const surface of SURFACES) {
      expect(contrast(ink, over(c("--color-primary"), alpha, c(surface))), `ink on primary/${alpha * 100} over ${surface}`).toBeGreaterThanOrEqual(TEXT);
    }
    // Why the ink is dark: white on this green can't be read.
    expect(contrast([255, 255, 255], c("--color-primary"))).toBeLessThan(1.5);
  });

  it("a link on the tinted green of a selected row or card (5% to 15%): at least 4.5:1", () => {
    for (const alpha of [0.05, 0.1, 0.15]) for (const surface of SURFACES) {
      expect(contrast(c("--color-link"), over(c("--color-primary"), alpha, c(surface))), `link on primary/${alpha * 100} over ${surface}`).toBeGreaterThanOrEqual(TEXT);
    }
  });

  it("white on the destructive fill, and on its 90% hover: at least 4.5:1", () => {
    const white = c("--color-destructive-foreground");
    expect(contrast(white, c("--color-destructive"))).toBeGreaterThanOrEqual(TEXT);
    for (const surface of SURFACES) {
      expect(contrast(white, over(c("--color-destructive"), 0.9, c(surface))), `over ${surface}`).toBeGreaterThanOrEqual(TEXT);
    }
  });

  it("keeps the decorative rule off the control boundary", () => {
    expect(theme.get("--color-rule")).not.toBe(theme.get("--color-border"));
    expect(theme.get("--color-input")).toBe(theme.get("--color-border"));
  });
});

// Phase C: the utilities paint gradients, and axe can't measure text on a gradient (it reports "incomplete", never a
// violation). So the ratios are computed here at every gradient stop, at rest and under the hover brightness.
describe("surfaces and keys (index.css utilities)", () => {
  const utility = (name: string) => {
    const block = blocks.find((b) => b.path.length === 1 && b.path[0] === `@utility ${name}`);
    if (!block) throw new Error(`index.css: @utility ${name} not found`);
    return block.decls;
  };
  /** The gradient's colour stops: literal hex values, or tokens. */
  const stops = (name: string): Rgb[] => {
    const image = utility(name).get("background-image") ?? "";
    const found = [...image.matchAll(/#[0-9a-f]{6}|var\((--color-[a-z-]+)\)/gi)].map((m) => (m[1] ? c(m[1]) : hexToRgb(m[0])));
    if (found.length < 2) throw new Error(`${name}: expected a gradient, got "${image}"`);
    return found;
  };
  /** `filter: brightness(k)`, as the browser applies it to every channel. */
  const lit = (colour: Rgb, k: number): Rgb => colour.map((v) => Math.min(255, Math.round(v * k))) as Rgb;

  it.each([["key-raised", "--color-foreground", 1.15], ["key-lit", "--color-primary-foreground", 1.1]] as const)(
    "%s: its label reaches 4.5:1 at every stop, at rest and on hover", (name, text, hover) => {
      for (const stop of stops(name)) for (const k of [1, hover]) {
        expect(contrast(lit(c(text), k), lit(stop, k)), `${text} on ${stop.join(",")} at ${k}`).toBeGreaterThanOrEqual(TEXT);
      }
    });

  it("a destructive key's label reaches 4.5:1 on hover too", () => {
    expect(contrast(lit(c("--color-destructive-foreground"), 1.1), lit(c("--color-destructive"), 1.1))).toBeGreaterThanOrEqual(TEXT);
  });

  it("a raised key's border reaches 3:1 against its own face and against every surface it sits on", () => {
    for (const face of [...stops("key-raised"), ...SURFACES.map(c)]) expect(contrast(c("--color-border"), face)).toBeGreaterThanOrEqual(NON_TEXT);
  });

  it("the green key stands out from every surface by itself, and the focus ring from the gap around a key", () => {
    for (const surface of SURFACES) {
      for (const stop of stops("key-lit")) expect(contrast(stop, c(surface)), surface).toBeGreaterThanOrEqual(NON_TEXT);
      expect(contrast(c("--color-ring"), c(surface)), surface).toBeGreaterThanOrEqual(NON_TEXT);
    }
  });

  // D64: a gradient on the ground hides every text on a public page from axe's contrast check, so it is computed here. The
  // rings behind the first screen lighten the ground by 5% white, still darker than the lightest surface.
  it("page-ground with the rings on it: no lighter than the surfaces checked above", () => {
    const light = (colour: Rgb) => contrast(colour, [0, 0, 0]);
    const lightest = Math.max(...SURFACES.map((s) => light(c(s))));
    for (const stop of stops("page-ground")) expect(light(over([255, 255, 255], 0.05, stop))).toBeLessThan(lightest);
    expect(utility("page-grooves").get("background-image")).toContain("rgb(255 255 255 / .05)");
  });

  it.each(["surface-plate", "surface-quiet", "page-ground"])("%s: text and control edges keep their ratios at every stop", (name) => {
    for (const stop of stops(name)) {
      for (const token of ["--color-card-foreground", "--color-muted-foreground", "--color-link", "--color-destructive-text", "--color-success-text",
        "--color-warning-text", "--color-info-text"]) expect(contrast(c(token), stop), token).toBeGreaterThanOrEqual(TEXT);
      for (const token of ["--color-border", "--color-ring", "--color-line-ai", "--color-line-person"]) {
        expect(contrast(c(token), stop), token).toBeGreaterThanOrEqual(NON_TEXT);
      }
    }
  });

  it.each(["surface-plate", "surface-quiet", "surface-well", "key-raised", "key-lit", "key-danger", "record-disc"])(
    "%s gives its shadow to Tailwind's composed box-shadow, so a focus ring is drawn on top of it", (name) => {
      const decls = utility(name);
      expect(decls.get("--tw-shadow")).toBeTruthy();
      expect(decls.get("box-shadow")).toBe(
        "var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)");
    });

  it("a pressed key keeps a shorter edge, unless it is refused", () => {
    for (const name of ["key-raised", "key-lit", "key-danger"]) {
      const pressed = blocks.find((b) => b.path[0] === `@utility ${name}` && b.path[1] === '&:active:not([aria-disabled="true"])');
      expect(utility(name).get("--tw-shadow"), name).toMatch(/, 0 3px 0 #/);
      expect(pressed?.decls.get("--tw-shadow"), name).toMatch(/, 0 1px 0 #/);
    }
  });

  it("only the green key glows, and the admin area turns the glow off on <body>, where dialogs land (PD163)", () => {
    const glows = blocks.filter((b) => [...b.decls.values()].some((v) => v.includes("var(--glow-key)"))).map((b) => b.path[0]);
    expect([...new Set(glows)]).toEqual(["@utility key-lit"]);
    const glow = (path: string) => blocks.find((b) => b.path.length === 1 && b.path[0] === path && b.decls.has("--glow-key"))?.decls.get("--glow-key");
    expect(glow(":root")).toContain("rgb(108 255 58 / .45)");
    expect(glow('body:has([data-area="admin"])')).toBe("0 0 0 transparent");
  });
});
