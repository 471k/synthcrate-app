import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import { AppThemeScope } from "@/shared/components/AppThemeScope";
import { Wordmark } from "@/shared/components/Wordmark";

// UX7: one After Hours scope for every SPA page, painting the canvas; UX6: the monogram placeholder.
describe("AppThemeScope (UX7)", () => {
  it("renders exactly one After Hours scope that paints the canvas and wraps its children", () => {
    const { container } = render(<AppThemeScope><p>Any page</p></AppThemeScope>);
    const scopes = container.querySelectorAll('[data-theme="after-hours"]');
    expect(scopes).toHaveLength(1);
    expect(scopes[0]).toHaveClass("bg-background");
    expect(scopes[0]).toHaveClass("min-h-screen");
    expect(scopes[0]).toContainElement(screen.getByText("Any page"));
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
