import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import indexCss from "../../../../index.css?raw";
import { contrast, parseColour, parseCssBlocks } from "@/test/contrast";
import { Input } from "../input";
import { PasswordInput } from "../password-input";
import { Select, SelectTrigger, SelectValue } from "../select";
import { Textarea } from "../textarea";

// D56 (PD127): an invalid field (aria-invalid="true") shows a red border in both themes. The colour is the destructive
// *text* token, not the destructive fill: as a border the dark fill measured 1.77:1 (D55-C1), the text token 3:1 or
// more on every surface a field renders on (WCAG 1.4.11; run report D56 Step 1). jsdom can't resolve the cascade, so
// the painted colour is asserted in e2e/border-colours.spec.ts; this file pins the classes and the token pairs.

const INVALID_BORDER = "aria-invalid:border-destructive-text";
const classesOf = (el: HTMLElement) => (el.getAttribute("class") ?? "").split(/\s+/);

describe("shared fields: the invalid border class", () => {
  it("Input carries it beside its red focus ring", () => {
    render(<Input aria-label="Name" aria-invalid />);
    const cls = classesOf(screen.getByRole("textbox", { name: "Name" }));
    expect(cls).toContain(INVALID_BORDER);
    expect(cls).toContain("aria-invalid:focus-visible:ring-destructive");
    expect(cls).toContain("border-input");
  });

  it("PasswordInput gets it through Input", () => {
    const { container } = render(<PasswordInput aria-label="Password" aria-invalid />);
    expect(classesOf(container.querySelector("input")!)).toContain(INVALID_BORDER);
  });

  it("Textarea carries it", () => {
    render(<Textarea aria-label="Message" aria-invalid />);
    expect(classesOf(screen.getByRole("textbox", { name: "Message" }))).toContain(INVALID_BORDER);
  });

  it("SelectTrigger carries it", () => {
    render(
      <Select>
        <SelectTrigger aria-label="Type" aria-invalid>
          <SelectValue placeholder="Choose" />
        </SelectTrigger>
      </Select>,
    );
    expect(classesOf(screen.getByRole("combobox", { name: "Type" }))).toContain(INVALID_BORDER);
  });

  it("never uses the destructive fill as a field border (1.77:1 in dark, D55-C1)", () => {
    render(<Input aria-label="Name" aria-invalid />);
    const cls = classesOf(screen.getByRole("textbox", { name: "Name" }));
    expect(cls.filter((c) => /(^|:)border-destructive(\/\d+)?$/.test(c))).toEqual([]);
  });
});

// The token pairs behind the class, in the four contexts a field renders in: the destructive text colour against the
// field's own background (bg-background) and the surfaces fields sit on (page, card, dialog/popover).
const blocks = parseCssBlocks(indexCss);
const DARK = "@media (prefers-color-scheme: dark)";
const isScope = (h: string) => h.startsWith('[data-theme="after-hours"]');
const theme = blocks.find((b) => b.path.length === 1 && b.path[0] === "@theme");
const darkRoots = blocks.filter((b) => b.path.length === 2 && b.path[0] === DARK && b.path[1] === ":root");
const scopedLight = blocks.find((b) => b.path.length === 1 && isScope(b.path[0]));
const scopedDark = blocks.find((b) => b.path.length === 2 && b.path[0] === DARK && isScope(b.path[1]));

type Context = "light" | "dark" | "after-hours light" | "after-hours dark";
function token(name: string, ctx: Context): string {
  const unscopedLight = theme?.decls.get(name);
  const unscopedDark = darkRoots.map((b) => b.decls.get(name)).find((v) => v !== undefined) ?? unscopedLight;
  const value = {
    light: unscopedLight,
    dark: unscopedDark,
    "after-hours light": scopedLight?.decls.get(name) ?? unscopedLight,
    "after-hours dark": scopedDark?.decls.get(name) ?? scopedLight?.decls.get(name) ?? unscopedDark,
  }[ctx];
  if (value === undefined) throw new Error(`index.css: ${name} has no value in ${ctx}`);
  return value;
}

describe("index.css: --color-destructive-text as a field border", () => {
  const CONTEXTS: Context[] = ["light", "dark", "after-hours light", "after-hours dark"];
  const SURFACES = ["--color-background", "--color-card", "--color-popover"];
  for (const ctx of CONTEXTS) {
    for (const surface of SURFACES) {
      it(`reaches 3:1 against ${surface} (${ctx})`, () => {
        const ratio = contrast(parseColour(token("--color-destructive-text", ctx)), parseColour(token(surface, ctx)));
        expect(ratio).toBeGreaterThanOrEqual(3);
      });
    }
  }
});
