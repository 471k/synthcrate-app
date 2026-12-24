import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import { AppThemeScope } from "@/shared/components/AppThemeScope";
import { Wordmark } from "@/shared/components/Wordmark";

// The box around every SPA page (UX7; without a palette of its own since D63); UX6: the monogram placeholder.
describe("AppThemeScope", () => {
  it("is one box that paints the canvas, wraps its children and carries no theme attribute", () => {
    const { container } = render(<AppThemeScope><p>Any page</p></AppThemeScope>);
    expect(container.children).toHaveLength(1);
    const box = container.children[0] as HTMLElement;
    expect(box).toHaveClass("bg-background", "min-h-screen");
    expect(box.getAttributeNames()).toEqual(["class"]);
    expect(box).toContainElement(screen.getByText("Any page"));
  });
});

describe("Wordmark monogram variant (UX6)", () => {
  it("renders the letter S in the wordmark family and weight, hidden from assistive technology", () => {
    const { container } = render(<Wordmark variant="monogram" className="text-lg" />);
    const mark = container.querySelector("span");
    expect(mark).toHaveTextContent(/^S$/);
    expect(mark).toHaveAttribute("aria-hidden", "true");
    expect(mark?.className).toContain("font-wordmark");
    expect(mark?.className).toContain("font-bold");
    expect(mark?.className).toContain("text-lg");
  });

  it("still renders the full name by default", () => {
    render(<Wordmark />);
    expect(screen.getByText("SynthCrate")).not.toHaveAttribute("aria-hidden");
  });
});
