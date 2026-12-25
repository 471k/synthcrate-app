import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { Provider } from "react-redux";

import { ConfirmEmailNotice } from "@/features/account/components/ConfirmEmailNotice";
import { UnconfirmedEmailNotice } from "@/features/account/components/UnconfirmedEmailNotice";
import { useEmailUnconfirmed } from "@/features/account/useEmailUnconfirmed";
import { setCredentials } from "@/features/auth/authSlice";
import type { Role } from "@/shared/types/roles";
import { API, makeAccountStore, myAccount, PASSWORD_ACCOUNT, refusal } from "./accountTestKit";

const RESEND = `${API}/auth/resend-verification`;
const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); localStorage.clear(); });
afterAll(() => server.close());

function renderWithStore(ui: React.ReactElement, store = makeAccountStore()) {
  render(<Provider store={store}>{ui}</Provider>);
  return store;
}

async function askAgain() {
  await userEvent.click(screen.getByRole("button", { name: "Send the link again" }));
}

describe("ConfirmEmailNotice (D68, SE11)", () => {
  beforeEach(() => { server.use(myAccount({ ...PASSWORD_ACCOUNT, emailConfirmed: false })); });

  it("says what confirming is for, and nothing else until the link is asked for", () => {
    renderWithStore(<ConfirmEmailNotice />);
    expect(screen.getByRole("region", { name: "Confirm your email" })).toHaveTextContent("Confirm your email to upload and publish.");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });

  it("says the link was sent", async () => {
    let asked = 0;
    server.use(http.post(RESEND, () => { asked += 1; return new HttpResponse(null, { status: 204 }); }));
    renderWithStore(<ConfirmEmailNotice />);
    await askAgain();
    await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent("Sent. Open the link in the email within an hour."));
    expect(asked).toBe(1);
  });

  it("says to wait after too many", async () => {
    server.use(http.post(RESEND, () => refusal(429, "Too many requests. Please slow down.")));
    renderWithStore(<ConfirmEmailNotice />);
    await askAgain();
    expect(await screen.findByRole("alert")).toHaveTextContent("Wait an hour, then try again.");
  });

  it("says when it could not be sent, and can be tried again", async () => {
    server.use(http.post(RESEND, () => refusal(503, "x"), { once: true }), http.post(RESEND, () => new HttpResponse(null, { status: 204 })));
    renderWithStore(<ConfirmEmailNotice inCard />);
    await askAgain();
    expect(await screen.findByRole("alert")).toHaveTextContent("The link could not be sent.");
    await askAgain();
    await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent("Sent."));
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});

describe("UnconfirmedEmailNotice", () => {
  it("goes away when the person comes back to this tab, having opened the link in another", async () => {
    let confirmed = false;
    let asked = 0;
    server.use(http.get(`${API}/account/me`, () => { asked += 1; return HttpResponse.json({ ...PASSWORD_ACCOUNT, emailConfirmed: confirmed }); }));
    const store = makeAccountStore();
    store.dispatch(setCredentials({ user: { id: "u1", email: "lena@example.com", emailVerified: false }, token: "t", refreshToken: "r", role: "creator" }));
    renderWithStore(<UnconfirmedEmailNotice />, store);
    expect(await screen.findByRole("region", { name: "Confirm your email" })).toBeInTheDocument();
    confirmed = true;
    fireEvent.focus(window);
    await waitFor(() => expect(screen.queryByRole("region", { name: "Confirm your email" })).not.toBeInTheDocument());
    // Gone, it doesn't ask any more.
    const before = asked;
    fireEvent.focus(window);
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(asked).toBe(before);
  });
});

describe("useEmailUnconfirmed", () => {
  function Probe() {
    return <p>{useEmailUnconfirmed() ? "unconfirmed" : "fine"}</p>;
  }

  function signedIn(role: Role, emailVerified: boolean) {
    const store = makeAccountStore();
    store.dispatch(setCredentials({ user: { id: "u1", email: "lena@example.com", emailVerified }, token: "t", refreshToken: "r", role }));
    return store;
  }

  it("asks the server when the token says no", async () => {
    server.use(myAccount({ ...PASSWORD_ACCOUNT, emailConfirmed: false }));
    renderWithStore(<Probe />, signedIn("creator", false));
    expect(screen.getByText("fine")).toBeInTheDocument();
    expect(await screen.findByText("unconfirmed")).toBeInTheDocument();
  });

  it("believes the server over an older token", async () => {
    let asked = false;
    server.use(http.get(`${API}/account/me`, () => { asked = true; return HttpResponse.json(PASSWORD_ACCOUNT); }));
    renderWithStore(<Probe />, signedIn("creator", false));
    await waitFor(() => expect(asked).toBe(true));
    expect(screen.getByText("fine")).toBeInTheDocument();
  });

  it.each([["creator", true], ["admin", false]] as const)("doesn't ask for %s when the token says %s", async (role, verified) => {
    let asked = false;
    server.use(http.get(`${API}/account/me`, () => { asked = true; return HttpResponse.json({ ...PASSWORD_ACCOUNT, emailConfirmed: false }); }));
    renderWithStore(<Probe />, signedIn(role, verified));
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(asked).toBe(false);
    expect(screen.getByText("fine")).toBeInTheDocument();
  });
});
