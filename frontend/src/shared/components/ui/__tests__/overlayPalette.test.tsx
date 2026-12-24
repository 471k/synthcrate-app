import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
// `?raw` gives index.css's source text (vite.config.ts lets this one stylesheet through
// Vitest's CSS stubbing), so the rules under test are the ones that actually ship.
import indexCss from "../../../../index.css?raw";
import { parseCssBlocks } from "@/test/contrast";

import { Dialog, DialogContent, DialogDescription, DialogTitle, DialogTrigger } from "../dialog";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "../select";

// Radix portals every overlay to <body>, outside the app's own tree. Until D63 the palette was scoped to a wrapper in
// that tree, so index.css had to reach the portals with extra selectors. Now the values are on :root (@theme), so a
// portal inherits them wherever it lands. jsdom can't resolve the cascade: the painted colours are asserted in
// e2e/accessibility.spec.ts and dark-only.spec.ts. This pins the premise, that overlays land outside the wrapper, and the
// rule that follows from it, that no selector may carry a palette of its own.

/** The element Radix actually inserted under <body> for this overlay. */
function portalRoot(el: HTMLElement): HTMLElement {
  let node: HTMLElement = el;
  while (node.parentElement && node.parentElement !== document.body) node = node.parentElement;
  expect(node.parentElement).toBe(document.body);
  return node;
}

/** Render like the real app: inside <div id="root">. */
function renderApp(ui: ReactNode) {
  const root = document.createElement("div");
  root.id = "root";
  document.body.appendChild(root);
  return render(ui, { container: root });
}

function DialogDemo() {
  return (
    <Dialog>
      <DialogTrigger>Open dialog</DialogTrigger>
      <DialogContent>
        <DialogTitle>Delete this track?</DialogTitle>
        <DialogDescription>Listeners can no longer find it.</DialogDescription>
      </DialogContent>
    </Dialog>
  );
}

function SelectDemo() {
  return (
    <Select>
      <SelectTrigger aria-label="Genre"><SelectValue placeholder="Pick one" /></SelectTrigger>
      <SelectContent>
        <SelectItem value="1">Ambient</SelectItem>
        <SelectItem value="2">Techno</SelectItem>
      </SelectContent>
    </Select>
  );
}

afterEach(() => {
  cleanup();
  document.body.innerHTML = "";
});

describe("overlays need no scope (D63)", () => {
  it("a Dialog lands on <body>, outside #root, and still under :root", async () => {
    renderApp(<DialogDemo />);
    await userEvent.setup().click(screen.getByRole("button", { name: "Open dialog" }));
    const dialog = await screen.findByRole("dialog", { name: "Delete this track?" });
    expect(document.getElementById("root")).not.toContainElement(dialog);
    expect(portalRoot(dialog).closest(":root")).toBe(document.documentElement);
  });

  it("a Select listbox lands on <body>, outside #root, and still under :root", async () => {
    renderApp(<SelectDemo />);
    await userEvent.setup().click(screen.getByRole("combobox", { name: "Genre" }));
    const listbox = await screen.findByRole("listbox");
    expect(document.getElementById("root")).not.toContainElement(listbox);
    expect(portalRoot(listbox).closest(":root")).toBe(document.documentElement);
  });

  it("index.css sets the palette in @theme only: no selector gives one part of the page other colours", () => {
    const setters = parseCssBlocks(indexCss)
      .filter((b) => [...b.decls.keys()].some((k) => k.startsWith("--color-")))
      .map((b) => b.path.join(" › "));
    expect(setters).toEqual(["@theme"]);
  });
});
