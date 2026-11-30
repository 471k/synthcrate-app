import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SiteFooter } from "@/shared/components/SiteFooter";

function renderFooter() {
  render(
    <MemoryRouter>
      <SiteFooter />
    </MemoryRouter>,
  );
}

describe("SiteFooter", () => {
  afterEach(cleanup);

  it("renders the current year in the copyright line", () => {
    renderFooter();
    const year = String(new Date().getFullYear());
    expect(screen.getByText(new RegExp(`© ${year} SynthCrate`))).toBeInTheDocument();
  });

  it.each([
    ["Privacy Policy", "/privacy"],
    ["Terms of Service", "/terms"],
    ["Contact", "/contact"],
  ])("links %s to the real route %s", (label, href) => {
    renderFooter();
    expect(screen.getByRole("link", { name: label })).toHaveAttribute("href", href);
  });

  // UX9 (2026-11-28): the Refund Policy describes the dormant Billing module, routed only while its switch is on.
  it("has no Refund Policy link while Billing is off", () => {
    renderFooter();
    expect(screen.queryByRole("link", { name: /refund policy/i })).not.toBeInTheDocument();
  });
});
