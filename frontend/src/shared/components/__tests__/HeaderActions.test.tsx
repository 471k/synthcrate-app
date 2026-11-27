import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// HeaderActions' own job is the fold: which controls sit in the bar and which move into "More". HelpMenu and the
// notification bell have their own tests, so they are stubbed here; the stub shows the props HeaderActions hands
// HelpMenu (whether it shows its own trigger, and whether its sheet is open).
vi.mock("@/features/help/components/HelpMenu", () => ({
  HelpMenu: ({ showTrigger, open, headerFolded }: { showTrigger?: boolean; open?: boolean; headerFolded?: boolean }) => (
    <div data-testid="help-menu" data-show-trigger={String(showTrigger)} data-open={String(open)} data-folded={String(headerFolded)}>
      {showTrigger && <button type="button" aria-label="Open help menu">?</button>}
    </div>
  ),
}));
vi.mock("@/features/notifications/components/NotificationBell", () => ({
  NotificationBell: () => <button type="button" aria-label="Notifications">bell</button>,
}));

import { HeaderActions } from "../HeaderActions";

afterEach(cleanup);

function renderActions(props: { folded: boolean; onFeedback?: () => void }) {
  return render(
    <HeaderActions
      folded={props.folded}
      onFeedback={props.onFeedback}
      help={{}}
      userMenu={<button type="button" aria-label="User menu">me</button>}
    />,
  );
}

describe("HeaderActions", () => {
  it("with room, shows Send feedback, Help, the bell and the account menu inline, and no More", () => {
    renderActions({ folded: false, onFeedback: vi.fn() });
    expect(screen.getByRole("button", { name: "Send feedback" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Open help menu" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Notifications" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "User menu" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^More/ })).not.toBeInTheDocument();
  });

  it("folded, moves Help and Send feedback into More; the bell and the account menu stay", async () => {
    const onFeedback = vi.fn();
    const user = userEvent.setup();
    renderActions({ folded: true, onFeedback });

    expect(screen.queryByRole("button", { name: "Send feedback" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Open help menu" })).not.toBeInTheDocument();
    expect(screen.getByTestId("help-menu")).toHaveAttribute("data-folded", "true");
    expect(screen.getByRole("button", { name: "Notifications" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "User menu" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /^More/ }));
    expect(screen.getByRole("menuitem", { name: "Help" })).toBeInTheDocument();
    await user.click(screen.getByRole("menuitem", { name: "Send feedback" }));
    expect(onFeedback).toHaveBeenCalledOnce();
  });

  it("folded, Help in More opens the Help sheet that HelpMenu keeps mounted", async () => {
    const user = userEvent.setup();
    renderActions({ folded: true, onFeedback: vi.fn() });
    expect(screen.getByTestId("help-menu")).toHaveAttribute("data-open", "false");
    await user.click(screen.getByRole("button", { name: /^More/ }));
    await user.click(screen.getByRole("menuitem", { name: "Help" }));
    expect(screen.getByTestId("help-menu")).toHaveAttribute("data-open", "true");
  });

  // A listener or an admin has only Help to fold, and a menu holding one item would just swap one control for another.
  it("folded with nothing but Help to fold, keeps Help in the bar and shows no More", () => {
    renderActions({ folded: true });
    expect(screen.getByRole("button", { name: "Open help menu" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^More/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Send feedback" })).not.toBeInTheDocument();
  });
});
