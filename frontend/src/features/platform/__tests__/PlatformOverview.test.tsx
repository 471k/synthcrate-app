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
      [/conduct reports/i, "/platform/conduct-reports"],
      [/help insights/i, "/platform/help-insights"],
      [/plans/i, "/platform/plans"],
    ] as const) {
      expect(tools.getByRole("link", { name })).toHaveAttribute("href", href);
    }
    expect(screen.queryByText(/mrr|subscription|studios/i)).not.toBeInTheDocument();
  });
});
