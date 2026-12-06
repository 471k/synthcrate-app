import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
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

  // DA5 (D48): Help on every public page, first in the footer's links; a plain link to the static manual.
  it("links Help first, to the user manual", () => {
    renderFooter();
    const nav = screen.getByRole("navigation", { name: "Help and policy links" });
    const links = within(nav).getAllByRole("link");
    expect(links.map((a) => a.textContent)).toEqual(["Help", "Privacy Policy", "Terms of Service", "Contact"]);
    expect(links[0]).toHaveAttribute("href", "/user-manual/index.html");
    expect(links[0].className).toBe(links[1].className);
  });

  // UX9 (2026-11-28): the Refund Policy describes the dormant Billing module, routed only while its switch is on.
  it("has no Refund Policy link while Billing is off", () => {
    renderFooter();
    expect(screen.queryByRole("link", { name: /refund policy/i })).not.toBeInTheDocument();
  });
});
