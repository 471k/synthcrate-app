import { describe, it, expect } from "vitest";
import indexCss from "../../index.css?raw";
import { parseCssBlocks } from "@/test/contrast";

// Guard (D55, PD126): the app-wide default border colour lives in Tailwind's base layer.
//
// Tailwind v4 puts its utilities in a cascade layer, and unlayered CSS beats every layer whatever the specificity. An
// unlayered `* { border-color: … }` (as index.css had from the extraction until D55) therefore silently cancelled every
// `border-<colour>` utility in the app: invalid fields got no red border, an active Discover filter no violet one. In
// `@layer base`, after Tailwind's preflight, the rule is still every element's default, and utilities override it.

const blocks = parseCssBlocks(indexCss);
const selectors = (header: string) => header.split(",").map((s) => s.trim());
const setsBorderColour = (decls: Map<string, string>) =>
  [...decls.keys()].some((p) => p === "border-color" || p === "border");
const isLayered = (path: string[]) => path.some((p) => p.startsWith("@layer"));

describe("index.css: default border colour", () => {
  it("has no unlayered rule that sets the border colour of every element", () => {
    const offenders = blocks.filter(
      (b) => !isLayered(b.path) && selectors(b.path[b.path.length - 1]).includes("*") && setsBorderColour(b.decls),
    );
    expect(offenders.map((b) => b.path.join(" › "))).toEqual([]);
  });

  it("puts the `*` default inside @layer base, with --color-border", () => {
    const rules = blocks.filter((b) => b.path[b.path.length - 1] === "*" && b.decls.has("border-color"));
    expect(rules.map((b) => b.path)).toEqual([["@layer base", "*"]]);
    expect(rules[0].decls.get("border-color")).toBe("var(--color-border)");
  });

  it("imports Tailwind first, so the rule comes after preflight's `border: 0 solid` in the base layer", () => {
    const code = indexCss.replace(/\/\*[\s\S]*?\*\//g, "").trim();
    expect(code.startsWith('@import "tailwindcss";')).toBe(true);
  });
});
