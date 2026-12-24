import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, act } from "@testing-library/react";
import { toast } from "sonner";
import type { ReactNode } from "react";
import indexCss from "../../../../index.css?raw";
import { Toaster } from "../sonner";

// The toaster resolves its colours from index.css's Sonner-variable rule, which reads app tokens it inherits from :root.
// jsdom cannot resolve the cascade (the painted colours are asserted in a real browser in e2e/accessibility.spec.ts), but
// it does evaluate selectors in Element.matches(), so this pins that a REAL rendered toaster is matched by the toast rule.

const src = indexCss.replace(/\/\*[\s\S]*?\*\//g, "");
const TOAST_RULE = ":root [data-sonner-toaster][data-sonner-theme]";

function renderApp(ui: ReactNode) {
  const root = document.createElement("div");
  root.id = "root";
  document.body.appendChild(root);
  return render(ui, { container: root });
}

async function showToast(message: string): Promise<{ toaster: HTMLElement; item: HTMLElement }> {
  act(() => { toast.success(message); });
  const text = await screen.findByText(message);
  const item = text.closest("[data-sonner-toast]") as HTMLElement;
  const toaster = text.closest("[data-sonner-toaster]") as HTMLElement;
  expect(item).not.toBeNull();
  expect(toaster).not.toBeNull();
  return { toaster, item };
}

afterEach(() => {
  act(() => { toast.dismiss(); });
  cleanup();
  document.body.innerHTML = "";
});

describe("Toaster theming", () => {
  it("index.css carries the toast variable rule", () => {
    expect(src).toContain(`${TOAST_RULE} {`);
  });

  it("is matched by the toast rule, in Sonner's dark theme whatever the device asks for (PD162)", async () => {
    renderApp(<Toaster />);
    const { toaster, item } = await showToast("Saved");
    expect(toaster.matches(TOAST_RULE)).toBe(true);
    expect(toaster.getAttribute("data-sonner-theme")).toBe("dark");
    // Sonner paints it (data-styled) — no dead Tailwind colour classes passed through.
    expect(item.getAttribute("data-styled")).toBe("true");
    expect(item.className).not.toMatch(/\b(bg|text|border)-/);
  });
});
