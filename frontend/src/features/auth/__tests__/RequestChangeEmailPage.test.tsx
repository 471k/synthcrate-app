import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { toast } from "sonner";

import { MemoryRouter } from "react-router-dom";
import { RequestChangeEmailPage } from "@/features/auth/components/RequestChangeEmailPage";
import {
  API, GENERIC_FAILURE, GOOGLE_ACCOUNT, PASSWORD_ACCOUNT, makeAccountStore, myAccount, refusal,
} from "@/features/account/__tests__/accountTestKit";
import { LocationProbe } from "@/features/account/__tests__/LocationProbe";

vi.mock("sonner", () => ({ toast: { error: vi.fn(), success: vi.fn() } }));

vi.mock("@/shared/components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential, nonce }: { onCredential: (token: string) => void; nonce?: string }) => (
    <button type="button" data-nonce={nonce} onClick={() => onCredential("google-id-token")}>
      Google stub
    </button>
  ),
}));

let changeBodies: unknown[] = [];
let nonceBodies: unknown[] = [];
let linkBodies: unknown[] = [];

const server = setupServer(
  myAccount(PASSWORD_ACCOUNT),
  http.post(`${API}/auth/change-email`, async ({ request }) => {
    changeBodies.push(await request.json());
    return new HttpResponse(null, { status: 204 });
  }),
  http.post(`${API}/account/reauth/nonce`, async ({ request }) => {
    nonceBodies.push(await request.json());
    return HttpResponse.json({ nonce: "nonce-3", expiresAt: "2026-12-07T10:05:00Z" });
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
  vi.clearAllMocks();
  changeBodies = [];
  nonceBodies = [];
  linkBodies = [];
});
afterAll(() => server.close());

function renderPage(entry = "/account/change-email") {
  render(
    <Provider store={makeAccountStore()}>
      <MemoryRouter initialEntries={[entry]}>
        <RequestChangeEmailPage />
        <LocationProbe />
      </MemoryRouter>
    </Provider>,
  );
}

describe("RequestChangeEmailPage", () => {
  it("renders current-password and new-email fields", async () => {
    renderPage();
    expect(await screen.findByLabelText(/current password/i)).toBeInTheDocument();
    expect(screen.getByLabelText(/new email address/i)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Confirm with Google" })).not.toBeInTheDocument();
  });

  it("shows a validation error for an invalid email", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/current password/i), "Password1!");
    await user.type(screen.getByLabelText(/new email address/i), "not-an-email");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/enter a valid email address/i)).toBeInTheDocument();
  });

  it("shows a validation error when current password is empty", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/required/i)).toBeInTheDocument();
  });

  it("submits and shows the confirmation message on success", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/current password/i), "Password1!");
    await user.type(screen.getByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/we sent a confirmation link/i)).toBeInTheDocument();
    // A password account sends what it always sent.
    expect(changeBodies).toEqual([{ currentPassword: "Password1!", newEmail: "new@test.com" }]);
  });

  it("shows an 'already in use' error on 409 conflict", async () => {
    server.use(
      http.post(`${API}/auth/change-email`, () =>
        HttpResponse.json({ status: 409, message: "That email is already in use." }, { status: 409 }),
      ),
    );
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/current password/i), "Password1!");
    await user.type(screen.getByLabelText(/new email address/i), "taken@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    await vi.waitFor(() => expect(toast.error).toHaveBeenCalledWith("That email is already in use."));
  });

  it("shows a generic error when the current password is wrong", async () => {
    server.use(
      http.post(`${API}/auth/change-email`, () =>
        HttpResponse.json({ status: 422, message: "Incorrect password." }, { status: 422 }),
      ),
    );
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/current password/i), "WrongPassword1!");
    await user.type(screen.getByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    await vi.waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith("Failed to start email change. Check your current password."));
  });

  // D53 (A4): five wrong passwords lock the account's actions for 15 minutes.
  it("says how long to wait when a password account is locked out", async () => {
    server.use(
      http.post(`${API}/auth/change-email`, () =>
        HttpResponse.json({ status: 429, code: "TOO_MANY_ATTEMPTS", message: "Too many attempts. Try again in 15 minutes." }, { status: 429 }),
      ),
    );
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/current password/i), "Password1!");
    await user.type(screen.getByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    await vi.waitFor(() => expect(toast.error).toHaveBeenCalledWith("Too many attempts. Try again in 15 minutes."));
  });
});

describe("RequestChangeEmailPage, an account without a password (D51, AS6)", () => {
  it("asks to confirm first: no current-password field and no address field yet", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    renderPage();

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Email me a link instead" })).toBeInTheDocument();
    expect(screen.queryByLabelText(/current password/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/new email address/i)).not.toBeInTheDocument();
  });

  it("Confirm with Google, then the new address: sends the token and the address, no password", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Confirm with Google" }));
    const google = await screen.findByRole("button", { name: "Google stub" });
    expect(nonceBodies).toEqual([{ action: "change-email" }]);
    expect(google).toHaveAttribute("data-nonce", "nonce-3");
    await user.click(google);

    await user.type(await screen.findByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/we sent a confirmation link/i)).toBeInTheDocument();
    expect(changeBodies).toEqual([{ newEmail: "new@test.com", googleIdToken: "google-id-token" }]);
  });

  it("Email me a link: asks for a change-email link", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Email me a link instead" }));

    expect(await screen.findByText(/check your inbox: the link works for 30 minutes\./i)).toBeInTheDocument();
    expect(linkBodies).toEqual([{ action: "change-email" }]);
    expect(changeBodies).toHaveLength(0);
  });

  it("opening the emailed link asks for the new address and sends the link's token", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=link-token-4");

    expect(await screen.findByText(/you opened the link from your email/i)).toBeInTheDocument();
    await user.type(screen.getByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/we sent a confirmation link/i)).toBeInTheDocument();
    expect(changeBodies).toEqual([{ newEmail: "new@test.com", confirmationToken: "link-token-4" }]);
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/change-email$/);
  });

  it("validates the address before anything is sent", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=link-token-4");

    await user.type(await screen.findByLabelText(/new email address/i), "not-an-email");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(/enter a valid email address/i)).toBeInTheDocument();
    expect(changeBodies).toHaveLength(0);
  });

  it("a refused confirmation shows the generic message and asks to confirm again", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/auth/change-email`, () => refusal(422, GENERIC_FAILURE)));
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=used-token");

    await user.type(await screen.findByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(GENERIC_FAILURE)).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/change-email$/);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("an address already in use says so, and the spent confirmation has to be given again", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/auth/change-email`, () => refusal(409, "That email is already in use.")));
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=link-token-4");

    await user.type(await screen.findByLabelText(/new email address/i), "taken@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(/that email is already in use\. confirm again to try another address\./i)).toBeInTheDocument();
  });

  it("a refusal checked before the confirmation keeps it and shows the server's reason", async () => {
    const reason = "Before changing your email, confirm with Google or set a password. Otherwise you couldn't sign in afterwards.";
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/auth/change-email`, () => refusal(422, reason)));
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=link-token-4");

    await user.type(await screen.findByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText(reason)).toBeInTheDocument();
    expect(screen.getByLabelText(/new email address/i)).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("?confirm=link-token-4");
  });

  it("too many failed confirmations shows the lockout message", async () => {
    server.use(
      myAccount(GOOGLE_ACCOUNT),
      http.post(`${API}/auth/change-email`, () => refusal(429, "Too many attempts. Try again in 15 minutes.")),
    );
    const user = userEvent.setup();
    renderPage("/account/change-email?confirm=link-token-4");

    await user.type(await screen.findByLabelText(/new email address/i), "new@test.com");
    await user.click(screen.getByRole("button", { name: /send confirmation link/i }));

    expect(await screen.findByText("Too many attempts. Try again in 15 minutes.")).toBeInTheDocument();
  });
});
