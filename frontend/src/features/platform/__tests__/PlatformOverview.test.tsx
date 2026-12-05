import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AdminDashboardPage } from "../components/AdminDashboardPage";
import { FEATURES } from "@/shared/config/features";

afterEach(cleanup);

// With the Billing module off (the default, P4) the admin lands on a plain overview of the always-on tools,
// not on the subscription and MRR dashboard whose endpoints are not mapped then.
describe("PlatformOverview (Billing off)", () => {
  it("every dormant-module switch defaults to off when nothing sets it", () => {
    expect(FEATURES).toEqual({ billing: false, payments: false, promoCodes: false, referrals: false });
  });

  it("the admin dashboard shows the always-on tools and nothing about subscriptions", () => {
    render(<MemoryRouter><AdminDashboardPage /></MemoryRouter>);
    expect(screen.getByRole("heading", { level: 1, name: "Platform Overview" })).toBeInTheDocument();
    const tools = within(screen.getByRole("list", { name: /admin tools/i }));
    for (const [name, href] of [
      [/live traffic/i, "/platform/traffic"],
      [/audit log/i, "/platform/audit-log"],
      [/feedback/i, "/platform/feedback"],
      [/moderation/i, "/platform/moderation"],
      [/help insights/i, "/platform/help-insights"],
      [/plans/i, "/platform/plans"],
    ] as const) {
      expect(tools.getByRole("link", { name })).toHaveAttribute("href", href);
    }
    expect(screen.queryByText(/mrr|subscription|studios/i)).not.toBeInTheDocument();
  });

  // At 1024px with 200% text a long word ("recorded") widened a two-column card past the page (e2e
  // mobile-header). jsdom has no layout, so this pins the classes; the e2e test measures the scroll.
  it("each tool's text can shrink and wrap inside its card", () => {
    render(<MemoryRouter><AdminDashboardPage /></MemoryRouter>);
    const link = within(screen.getByRole("list", { name: /admin tools/i })).getByRole("link", { name: /audit log/i });
    const text = within(link).getByText("Audit Log").parentElement;
    expect(text).toHaveClass("min-w-0", "break-words");
  });
});
