import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { LinkTabs } from "@/shared/components/LinkTabs";

const ITEMS = [
  { to: "/charts/top-100", label: "Top 100", current: false },
  { to: "/charts/hype", label: "Hype", current: true },
];

describe("LinkTabs", () => {
  it("is a named navigation of links, with the open one marked as the current page", () => {
    render(<MemoryRouter><LinkTabs label="Charts" items={ITEMS} /></MemoryRouter>);
    const links = within(screen.getByRole("navigation", { name: "Charts" })).getAllByRole("link");
    expect(links.map((a) => [a.textContent, a.getAttribute("href"), a.getAttribute("aria-current")])).toEqual([
      ["Top 100", "/charts/top-100", null], ["Hype", "/charts/hype", "page"],
    ]);
    expect(screen.queryByRole("tab")).not.toBeInTheDocument();
  });

  it("looks like the tabs: a channel with the open link raised, and 44 px targets", () => {
    render(<MemoryRouter><LinkTabs label="Charts" items={ITEMS} /></MemoryRouter>);
    expect(screen.getByRole("navigation")).toHaveClass("surface-well");
    expect(screen.getByRole("link", { name: "Hype" })).toHaveClass("key-raised", "min-h-11", "forced-colors:underline");
    expect(screen.getByRole("link", { name: "Top 100" })).not.toHaveClass("key-raised");
    expect(screen.getByRole("link", { name: "Top 100" })).toHaveClass("min-h-11");
  });
});
