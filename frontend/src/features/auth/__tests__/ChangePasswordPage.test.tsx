import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { toast } from "sonner";

import { ChangePasswordPage } from "@/features/auth/components/ChangePasswordPage";
import {
  API, GOOGLE_ACCOUNT, PASSWORD_ACCOUNT, makeAccountStore, myAccount, refusal,
} from "@/features/account/__tests__/accountTestKit";

vi.mock("sonner", () => ({ toast: { error: vi.fn(), success: vi.fn() } }));

let changeBodies: unknown[] = [];

const server = setupServer(
  myAccount(PASSWORD_ACCOUNT),
  http.patch(`${API}/auth/change-password`, async ({ request }) => {
    changeBodies.push(await request.json());
    return new HttpResponse(null, { status: 204 });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); vi.clearAllMocks(); changeBodies = []; });
afterAll(() => server.close());

function renderPage() {
  render(
    <Provider store={makeAccountStore()}>
      <MemoryRouter initialEntries={["/account/change-password"]}>
        <ChangePasswordPage />
      </MemoryRouter>
    </Provider>,
  );
}

describe("ChangePasswordPage", () => {
  it("shows the form at once, before the account has loaded, as it always did", () => {
    renderPage();
    expect(screen.getByLabelText("Current password")).toBeInTheDocument();
    expect(screen.getByLabelText("New password")).toBeInTheDocument();
    expect(screen.getByLabelText("Confirm new password")).toBeInTheDocument();
  });

  it("a password account changes its password with the same fields as before", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText("Current password"), "OldPassword1");
    await user.type(screen.getByLabelText("New password"), "NewPassword1");
    await user.type(screen.getByLabelText("Confirm new password"), "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Change password" }));

    await vi.waitFor(() => expect(toast.success).toHaveBeenCalledWith("Password changed."));
    expect(changeBodies).toEqual([{ currentPassword: "OldPassword1", newPassword: "NewPassword1" }]);
  });

  it("keeps its message when the current password is wrong", async () => {
    server.use(http.patch(`${API}/auth/change-password`, () => refusal(422, "Incorrect password.")));
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText("Current password"), "WrongPassword1");
    await user.type(screen.getByLabelText("New password"), "NewPassword1");
    await user.type(screen.getByLabelText("Confirm new password"), "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Change password" }));

    await vi.waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith("Failed to change password. Check your current password."));
  });

  // D53 (A4): five wrong passwords lock the account's actions for 15 minutes.
  it("says how long to wait when the account is locked out", async () => {
    server.use(http.patch(`${API}/auth/change-password`, () => refusal(429, "Too many attempts. Try again in 15 minutes.")));
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText("Current password"), "OldPassword1");
    await user.type(screen.getByLabelText("New password"), "NewPassword1");
    await user.type(screen.getByLabelText("Confirm new password"), "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Change password" }));

    await vi.waitFor(() => expect(toast.error).toHaveBeenCalledWith("Too many attempts. Try again in 15 minutes."));
  });

  // D51: a Google or Apple account has no current password to type.
  it("points an account without a password to Set a password instead of the form", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    renderPage();

    expect(await screen.findByText(/your account has no password yet/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Set a password" })).toHaveAttribute("href", "/account/set-password");
    expect(screen.queryByLabelText("Current password")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Change password" })).not.toBeInTheDocument();
  });

  it("keeps the form when the account can't be loaded", async () => {
    server.use(http.get(`${API}/account/me`, () => refusal(500, "Boom.")));
    renderPage();

    await vi.waitFor(() => expect(screen.getByLabelText("Current password")).toBeInTheDocument());
    expect(screen.queryByText(/no password yet/i)).not.toBeInTheDocument();
  });
});
