import { describe, it, expect } from "vitest";
// `?raw` returns the stylesheet source untransformed (vite.config.ts lets these through).
import indexCss from "../../index.css?raw";
import sonnerCss from "sonner/dist/styles.css?raw";
import { contrast, parseColour, parseCssBlocks, type Rgb } from "@/test/contrast";

// Toast theming (accessibility cleanup, 2026-11-04; one dark palette since D63).
//
// Sonner 2.0.8 ships unlayered CSS, which beats Tailwind v4's layered utilities regardless of
// specificity, so toasts are themed through Sonner's own custom properties in index.css. This
// file pins that wiring and recomputes, from the stylesheets themselves, the WCAG contrast of
// every toast pair. The painted colours of a real toast are asserted in
// e2e/accessibility.spec.ts (jsdom cannot resolve the cascade).

const blocks = parseCssBlocks(indexCss);
const TOAST_SELECTOR = ":root [data-sonner-toaster][data-sonner-theme]";

const theme = blocks.find((b) => b.path.length === 1 && b.path[0] === "@theme");
const toastRule = blocks.find((b) => b.path.length === 1 && b.path[0] === TOAST_SELECTOR);

/** A Sonner variable as index.css sets it (`var(--color-x)`), resolved to the token's value. */
function sonnerVar(name: string): Rgb {
  const raw = toastRule?.decls.get(name);
  const m = raw && /^var\((--color-[a-z-]+)\)$/.exec(raw);
  if (!m) throw new Error(`index.css toast rule: ${name} should be var(--color-…), got "${raw}"`);
  const value = theme?.decls.get(m[1]);
  if (value === undefined) throw new Error(`index.css: ${m[1]} has no value`);
  return parseColour(value);
}

/** Sonner's own hard-coded description colour in its dark theme (not exposed as a variable). */
function sonnerDescription(): Rgb {
  const header = "[data-sonner-toaster][data-sonner-theme='dark'] [data-description]";
  const value = parseCssBlocks(sonnerCss).find((b) => b.path[b.path.length - 1] === header)?.decls.get("color");
  if (!value) throw new Error("sonner styles.css: no dark description colour");
  // Sonner writes hsl(0, 0%, 91%) with commas; normalise that form.
  return parseColour(value.replace(/hsl\(\s*([\d.]+),\s*([\d.]+%),\s*([\d.]+%)\s*\)/, "hsl($1 $2 $3)"));
}

describe("toast theming (index.css → Sonner variables)", () => {
  it("sets Sonner's variables on a rule that out-ranks Sonner's own (0,2,0) theme rules", () => {
    expect(toastRule, `${TOAST_SELECTOR} block`).toBeDefined();
    // Three attribute/pseudo-class selectors: (0,3,0). Sonner's are (0,2,0) and its <style>
    // can load after index.css (production), so specificity has to settle the tie.
    expect(TOAST_SELECTOR.match(/\[|:root/g)).toHaveLength(3);
    for (const v of ["--normal-bg", "--normal-text", "--normal-border",
      "--success-bg", "--success-text", "--success-border", "--info-bg", "--info-text", "--info-border",
      "--warning-bg", "--warning-text", "--warning-border", "--error-bg", "--error-text", "--error-border"]) {
      expect(toastRule!.decls.get(v), v).toMatch(/^var\(--color-[a-z-]+\)$/);
    }
  });

  it("keeps Sonner's stylesheet unlayered (the reason Tailwind classes cannot style toasts)", () => {
    // If a Sonner upgrade ever layers its CSS, the classNames route becomes viable again and
    // this whole approach should be revisited — fail loudly rather than silently.
    expect(sonnerCss.length).toBeGreaterThan(1000);
    expect(sonnerCss).not.toMatch(/@layer/);
    expect(sonnerCss).toMatch(/background:\s*var\(--normal-bg\)/);
  });

  describe("every toast pair reaches WCAG AA", () => {
    it("toast text on toast background: >= 4.5:1", () => {
      expect(contrast(sonnerVar("--normal-text"), sonnerVar("--normal-bg"))).toBeGreaterThanOrEqual(4.5);
    });

    it("toast border against toast background (its only edge besides a 10% shadow): >= 3:1", () => {
      expect(contrast(sonnerVar("--normal-border"), sonnerVar("--normal-bg"))).toBeGreaterThanOrEqual(3);
    });

    it.each(["success", "info", "warning", "error"])("%s text >= 4.5:1 and border >= 3:1 on its background", (kind) => {
      const kindBg = sonnerVar(`--${kind}-bg`);
      expect(contrast(sonnerVar(`--${kind}-text`), kindBg), `${kind} text`).toBeGreaterThanOrEqual(4.5);
      expect(contrast(sonnerVar(`--${kind}-border`), kindBg), `${kind} border`).toBeGreaterThanOrEqual(3);
    });

    it("Sonner's own description colour on the toast background: >= 4.5:1", () => {
      expect(contrast(sonnerDescription(), sonnerVar("--normal-bg"))).toBeGreaterThanOrEqual(4.5);
    });
  });

  it("paints the palette's popover, not Sonner's stock #000", () => {
    expect(sonnerVar("--normal-bg")).toEqual([0x20, 0x20, 0x22]);
    expect(sonnerVar("--normal-text")).toEqual([0xf1, 0xf1, 0xf2]);
  });
});
