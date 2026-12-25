import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { AccountPage } from "@/features/account/components/AccountPage";
import {
  API, GOOGLE_ACCOUNT, PASSWORD_ACCOUNT, UNRECORDED_ACCOUNT, makeAccountStore, myAccount, onlyThisDevice, refusal,
} from "./accountTestKit";

const server = setupServer(myAccount(PASSWORD_ACCOUNT), onlyThisDevice());

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

function renderPage() {
  render(
    <Provider store={makeAccountStore()}>
      <MemoryRouter initialEntries={["/account"]}>
        <AccountPage />
      </MemoryRouter>
    </Provider>,
  );
}

const link = (name: string) => screen.queryByRole("link", { name: new RegExp(`^${name}`) });

describe("AccountPage (D51, AS8)", () => {
  it("shows the email, how a password account signs in, and its three actions", async () => {
    renderPage();

    expect(await screen.findByText("lena@example.com")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "Account" })).toBeInTheDocument();
    expect(screen.getByText("Email and password")).toBeInTheDocument();
    expect(link("Change email")).toHaveAttribute("href", "/account/change-email");
    expect(link("Change password")).toHaveAttribute("href", "/account/change-password");
    expect(link("Delete account")).toHaveAttribute("href", "/account/delete");
    expect(link("Set a password")).not.toBeInTheDocument();
  });

  it("offers a Google account Set a password where the others have Change password", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    renderPage();

    expect(await screen.findByText("Google")).toBeInTheDocument();
    expect(link("Set a password")).toHaveAttribute("href", "/account/set-password");
    expect(link("Change password")).not.toBeInTheDocument();
    expect(link("Change email")).toBeInTheDocument();
    expect(link("Delete account")).toBeInTheDocument();
  });

  it("lists every way the account signs in", async () => {
    server.use(myAccount({ email: "lena@example.com", hasPassword: true, signInMethods: ["password", "google", "apple"], emailConfirmed: true }));
    renderPage();

    const methods = within((await screen.findByText("How you sign in")).parentElement as HTMLElement).getAllByRole("listitem");
    expect(methods.map((m) => m.textContent)).toEqual(["Email and password", "Google", "Apple"]);
    expect(link("Change password")).toBeInTheDocument();
  });

  it("an account with no recorded method still says how it signs in", async () => {
    server.use(myAccount(UNRECORDED_ACCOUNT));
    renderPage();

    expect(await screen.findByText(/google or apple, the one you signed up with/i)).toBeInTheDocument();
    expect(link("Set a password")).toBeInTheDocument();
  });

  it("shows a loading state, and no actions, until the account arrives", async () => {
    renderPage();

    expect(screen.getByText(/loading your account/i)).toBeInTheDocument();
    expect(link("Delete account")).not.toBeInTheDocument();
    expect(await screen.findByText("lena@example.com")).toBeInTheDocument();
    expect(screen.queryByText(/loading your account/i)).not.toBeInTheDocument();
  });

  it("shows the devices signed in to the account (D68)", async () => {
    renderPage();

    expect(await screen.findByText(/Firefox on Windows/)).toBeInTheDocument();
    expect(screen.getByText("Your devices")).toBeInTheDocument();
  });

  it("offers a retry when the account can't be loaded", async () => {
    let calls = 0;
    server.use(
      http.get(`${API}/account/me`, () => {
        calls += 1;
        return calls === 1 ? refusal(500, "Boom.") : HttpResponse.json(PASSWORD_ACCOUNT);
      }),
    );
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByRole("alert")).toHaveTextContent(/we couldn't load your account/i);
    expect(link("Delete account")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByText("lena@example.com")).toBeInTheDocument();
  });

  // D68 (SE11): everyone sees it here, not only creators.
  it("shows the notice under an email that isn't confirmed yet", async () => {
    server.use(myAccount({ ...PASSWORD_ACCOUNT, emailConfirmed: false }));
    renderPage();
    expect(await screen.findByRole("region", { name: "Confirm your email" })).toBeInTheDocument();
  });

  it("shows no notice under a confirmed email", async () => {
    server.use(myAccount(PASSWORD_ACCOUNT));
    renderPage();
    expect(await screen.findByText(PASSWORD_ACCOUNT.email)).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Confirm your email" })).not.toBeInTheDocument();
  });
});
