import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { SetPasswordPage } from "@/features/account/components/SetPasswordPage";
import {
  API, GENERIC_FAILURE, GOOGLE_ACCOUNT, PASSWORD_ACCOUNT, makeAccountStore, refusal,
} from "./accountTestKit";
import { LocationProbe } from "./LocationProbe";

vi.mock("@/shared/components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential, nonce }: { onCredential: (token: string) => void; nonce?: string }) => (
    <button type="button" data-nonce={nonce} onClick={() => onCredential("google-id-token")}>
      Google stub
    </button>
  ),
}));

let setBodies: unknown[] = [];
let nonceBodies: unknown[] = [];
let linkBodies: unknown[] = [];
/** What GET account/me answers; the server says the account has a password once one was set. */
let hasPassword = false;

const server = setupServer(
  http.get(`${API}/account/me`, () =>
    HttpResponse.json(hasPassword ? { ...PASSWORD_ACCOUNT, signInMethods: ["password", "google"] } : GOOGLE_ACCOUNT)),
  http.post(`${API}/account/set-password`, async ({ request }) => {
    setBodies.push(await request.json());
    hasPassword = true;
    return new HttpResponse(null, { status: 204 });
  }),
  http.post(`${API}/account/reauth/nonce`, async ({ request }) => {
    nonceBodies.push(await request.json());
    return HttpResponse.json({ nonce: "nonce-7", expiresAt: "2026-12-07T10:05:00Z" });
  }),
  http.post(`${API}/account/action-links`, async ({ request }) => {
    linkBodies.push(await request.json());
    return new HttpResponse(null, { status: 202 });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => {
  server.resetHandlers();
  cleanup();
  setBodies = [];
  nonceBodies = [];
  linkBodies = [];
  hasPassword = false;
});
afterAll(() => server.close());

function renderPage(entry = "/account/set-password") {
  render(
    <Provider store={makeAccountStore()}>
      <MemoryRouter initialEntries={[entry]}>
        <SetPasswordPage />
        <LocationProbe />
      </MemoryRouter>
    </Provider>,
  );
}

async function fillPasswords(user: ReturnType<typeof userEvent.setup>, password: string, confirm = password) {
  await user.type(await screen.findByLabelText("New password"), password);
  await user.type(screen.getByLabelText("Confirm new password"), confirm);
}

describe("SetPasswordPage (D51, AS7)", () => {
  it("asks an account without a password to confirm first: no password fields yet", async () => {
    renderPage();

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Email me a link instead" })).toBeInTheDocument();
    expect(screen.queryByLabelText("New password")).not.toBeInTheDocument();
  });

  it("points an account that already has a password to Change password", async () => {
    hasPassword = true;
    renderPage();

    expect(await screen.findByText(/your account already has a password/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Change password" })).toHaveAttribute("href", "/account/change-password");
    expect(screen.queryByRole("button", { name: "Confirm with Google" })).not.toBeInTheDocument();
  });

  it("Confirm with Google, then the new password: sends both, and the success message stays", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Confirm with Google" }));
    const google = await screen.findByRole("button", { name: "Google stub" });
    expect(nonceBodies).toEqual([{ action: "set-password" }]);
    expect(google).toHaveAttribute("data-nonce", "nonce-7");
    await user.click(google);

    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByText(/your password is set/i)).toBeInTheDocument();
    expect(setBodies).toEqual([{ newPassword: "NewPassword1", googleIdToken: "google-id-token" }]);
    // The account is read again and now has a password: the page still says what just happened.
    await vi.waitFor(() => expect(hasPassword).toBe(true));
    expect(screen.getByText(/your password is set/i)).toBeInTheDocument();
    expect(screen.queryByText(/already has a password/i)).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to Account" })).toHaveAttribute("href", "/account");
  });

  it("Email me a link: asks for a set-password link", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Email me a link instead" }));

    expect(await screen.findByText(/check your inbox: the link works for 30 minutes\./i)).toBeInTheDocument();
    expect(linkBodies).toEqual([{ action: "set-password" }]);
  });

  it("opening the emailed link shows the password fields and sends its token, then leaves the URL", async () => {
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=link-token-9");

    expect(await screen.findByText(/you opened the link from your email/i)).toBeInTheDocument();
    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByText(/your password is set/i)).toBeInTheDocument();
    expect(setBodies).toEqual([{ newPassword: "NewPassword1", confirmationToken: "link-token-9" }]);
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/set-password$/);
  });

  it("checks the password before anything is sent", async () => {
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=link-token-9");

    await fillPasswords(user, "short", "short");
    await user.click(screen.getByRole("button", { name: "Set password" }));
    expect(await screen.findByText("At least 8 characters")).toBeInTheDocument();

    await user.clear(screen.getByLabelText("New password"));
    await user.clear(screen.getByLabelText("Confirm new password"));
    await fillPasswords(user, "NewPassword1", "NewPassword2");
    await user.click(screen.getByRole("button", { name: "Set password" }));
    expect(await screen.findByText("Passwords do not match")).toBeInTheDocument();

    expect(setBodies).toHaveLength(0);
  });

  it("a refused confirmation shows the generic message and asks to confirm again", async () => {
    server.use(http.post(`${API}/account/set-password`, () => refusal(422, GENERIC_FAILURE)));
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=used-token");

    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(GENERIC_FAILURE)).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/set-password$/);
  });

  it("a password the server's policy refuses keeps the confirmation and shows why", async () => {
    server.use(http.post(`${API}/account/set-password`, () => refusal(422, "Passwords must have at least one non alphanumeric character.")));
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=link-token-9");

    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByText(/at least one non alphanumeric character/i)).toBeInTheDocument();
    expect(screen.getByLabelText("New password")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("?confirm=link-token-9");
  });

  it("too many failed confirmations shows the lockout message", async () => {
    server.use(http.post(`${API}/account/set-password`, () => refusal(429, "Too many attempts. Try again in 15 minutes.")));
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=link-token-9");

    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByText("Too many attempts. Try again in 15 minutes.")).toBeInTheDocument();
    expect(screen.queryByText(/your password is set/i)).not.toBeInTheDocument();
  });

  it("a link sent to another account says so", async () => {
    server.use(http.post(`${API}/account/set-password`, () => refusal(404, "Not found.")));
    const user = userEvent.setup();
    renderPage("/account/set-password?confirm=someone-elses");

    await fillPasswords(user, "NewPassword1");
    await user.click(screen.getByRole("button", { name: "Set password" }));

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(/this link was sent to another account/i)).toBeInTheDocument();
  });
});
