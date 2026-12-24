import { describe, expect, it } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { contrast, parseColour, parseCssBlocks } from "../../src/test/contrast";

// D64: the user manual is a static page with its own <style>, so it repeats the palette. This pins that it stays the
// site's palette, dark only (PD162), and that every pair of colours it puts together can be read.
const read = (file: string) => readFileSync(resolve(import.meta.dirname, "../..", file), "utf8");
const html = read("public/user-manual/index.html");
const script = read("public/user-manual/manual.js");
const css = /<style>([\s\S]*?)<\/style>/.exec(html)?.[1] ?? "";
const vars = parseCssBlocks(css).find((b) => b.path.length === 1 && b.path[0] === ":root")!.decls;
const theme = parseCssBlocks(read("src/index.css")).find((b) => b.path.length === 1 && b.path[0] === "@theme")!.decls;

describe("the user manual's colours", () => {
  it.each([
    ["--bg", "background"], ["--bg-card", "card"], ["--bg-sidebar", "card"], ["--popover", "popover"], ["--raised", "secondary"],
    ["--hover", "accent"], ["--border", "rule"], ["--control", "border"], ["--text", "foreground"], ["--text-muted", "muted-foreground"],
    ["--link", "link"], ["--accent", "primary"], ["--accent-ink", "primary-foreground"], ["--warn", "destructive-text"],
  ])("%s is the site's %s", (name, token) => {
    expect(vars.get(name)?.toUpperCase()).toBe(theme.get(`--color-${token}`)?.toUpperCase());
  });

  it("has one set of colours: no light values, no theme attribute, no button for it", () => {
    expect(html).not.toMatch(/prefers-color-scheme|data-theme|theme-toggle|🌓/);
    expect(script).not.toMatch(/prefers-color-scheme|data-theme|theme-toggle|setItem\("manualTheme"/);
    // Outside the print rules, no colour is written by hand: white least of all.
    const screen = css.replace(/@media print \{[\s\S]*?\n\}/, "").replace(/:root \{[\s\S]*?\n\}/, "");
    expect(screen.match(/#[0-9a-f]{3,8}\b/gi) ?? []).toEqual([]);
  });

  it.each([
    ["--text", "--bg"], ["--text", "--bg-sidebar"], ["--text", "--popover"], ["--text", "--raised"], ["--text", "--hover"],
    ["--text-muted", "--bg"], ["--text-muted", "--bg-sidebar"], ["--text-muted", "--popover"], ["--text-muted", "--hover"],
    ["--link", "--bg"], ["--accent-ink", "--accent"],
  ])("%s on %s reaches 4.5:1", (text, surface) => {
    expect(contrast(parseColour(vars.get(text)!), parseColour(vars.get(surface)!))).toBeGreaterThanOrEqual(4.5);
  });

  it.each([["--control", "--bg"], ["--control", "--bg-sidebar"], ["--accent", "--raised"], ["--accent", "--bg"], ["--warn", "--bg"]])(
    "%s on %s, a boundary or a mark, reaches 3:1", (mark, surface) => {
      expect(contrast(parseColour(vars.get(mark)!), parseColour(vars.get(surface)!))).toBeGreaterThanOrEqual(3);
    });
});
