import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import authReducer from "@/features/auth/authSlice";
import { SiteFooter } from "@/shared/components/SiteFooter";

function renderFooter(token: string | null = null) {
  const store = configureStore({
    reducer: { auth: authReducer },
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    preloadedState: { auth: { user: null, token, role: null, refreshToken: null, pendingReferralCode: null } as any },
  });
  render(
    <Provider store={store}>
      <MemoryRouter>
        <SiteFooter />
      </MemoryRouter>
    </Provider>,
  );
}
const linksOf = (name: string) =>
  within(screen.getByRole("navigation", { name })).getAllByRole("link").map((a) => [a.textContent, a.getAttribute("href")]);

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

  // D64 (PD158): three groups, each a navigation landmark with its own name.
  it("groups where to listen and how to publish beside Help and the policies", () => {
    renderFooter();
    expect(linksOf("Listen")).toEqual([
      ["Discover", "/discover"], ["Top 100", "/charts/top-100"], ["Hype", "/charts/hype"], ["Staff picks", "/charts/staff-picks"], ["Search", "/search"]]);
    expect(linksOf("Create")).toEqual([["Create a creator account", "/creator-register"], ["Sign in", "/login"]]);
    expect(screen.getAllByRole("navigation")).toHaveLength(3);
    for (const link of screen.getAllByRole("link")) expect(link.className, link.textContent ?? "").toContain("min-h-8");
  });

  it("leaves Create out when signed in: there is nothing to sign in to", () => {
    renderFooter("token");
    expect(screen.queryByRole("navigation", { name: "Create" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Sign in" })).not.toBeInTheDocument();
    expect(screen.getAllByRole("navigation")).toHaveLength(2);
  });
});
