import { describe, it, expect, beforeAll, afterEach, afterAll, vi } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, RouterProvider, Routes, createMemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import { RoleGuard } from "@/app/router";
import { useAppSelector } from "@/app/hooks";
import { setCredentials } from "@/features/auth/authSlice";
import { DeleteAccountPage } from "@/features/account/components/DeleteAccountPage";
import { Role } from "@/shared/types/roles";
import {
  API, APPLE_ACCOUNT, GENERIC_FAILURE, GOOGLE_ACCOUNT, PASSWORD_ACCOUNT, UNRECORDED_ACCOUNT, makeAccountStore,
  myAccount, refusal,
} from "./accountTestKit";
import { LocationProbe } from "./LocationProbe";

// Google's button is its own iframe; here a plain button stands in and hands over an ID token.
vi.mock("@/shared/components/GoogleSignInButton", () => ({
  GoogleSignInButton: ({ onCredential, nonce }: { onCredential: (token: string) => void; nonce?: string }) => (
    <button type="button" data-nonce={nonce} onClick={() => onCredential("google-id-token")}>
      Google stub
    </button>
  ),
}));

let deleteBodies: unknown[] = [];
let nonceBodies: unknown[] = [];
let linkBodies: unknown[] = [];

const server = setupServer(
  myAccount(PASSWORD_ACCOUNT),
  http.post(`${API}/account/delete`, async ({ request }) => {
    deleteBodies.push(await request.json());
    return new HttpResponse(null, { status: 204 });
  }),
  http.post(`${API}/account/reauth/nonce`, async ({ request }) => {
    nonceBodies.push(await request.json());
    return HttpResponse.json({ nonce: "nonce-1", expiresAt: "2026-12-07T10:05:00Z" });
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
  deleteBodies = [];
  nonceBodies = [];
  linkBodies = [];
});
afterAll(() => server.close());

function renderPage(entry = "/account/delete", store = makeAccountStore()) {
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[entry]}>
        <Routes>
          <Route path="/account/delete" element={<><DeleteAccountPage /><LocationProbe /></>} />
          <Route path="/" element={<p>Home page</p>} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

describe("DeleteAccountPage, an account with a password", () => {
  it("says what is deleted and what stays before anything happens", async () => {
    renderPage();
    expect(screen.getByText(/published tracks, releases and profile stay public/i)).toBeInTheDocument();
    expect(screen.getByText(/your tour progress and notifications are deleted/i)).toBeInTheDocument();
    expect(await screen.findByLabelText(/your password/i)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /confirm with google/i })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /email me a link/i })).not.toBeInTheDocument();
  });

  it("requires the password", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));

    expect(await screen.findByText(/enter your password to confirm/i)).toBeInTheDocument();
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
  });

  it("cancelling the confirmation sends nothing", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/your password/i), "Password1!");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    expect(await screen.findByRole("alertdialog")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /keep my account/i }));

    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(deleteBodies).toHaveLength(0);
  });

  it("confirming sends the password alone, signs out and goes home", async () => {
    const user = userEvent.setup();
    const store = renderPage();

    await user.type(await screen.findByLabelText(/your password/i), "Password1!");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Home page")).toBeInTheDocument();
    expect(deleteBodies).toEqual([{ password: "Password1!" }]);
    expect(store.getState().auth.token).toBeNull();
  });

  it("shows the server's message when the password is wrong", async () => {
    server.use(
      http.post(`${API}/account/delete`, () => refusal(422, "That password isn't right, so your account was not deleted.")),
    );
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/your password/i), "wrong");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText(/that password isn't right/i)).toBeInTheDocument();
    expect(screen.queryByText("Home page")).not.toBeInTheDocument();
  });

  it("the confirmation is keyboard-operable", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText(/your password/i), "Password1!{Enter}");
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toBeInTheDocument();
    await user.keyboard("{Escape}");

    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(deleteBodies).toHaveLength(0);
  });
});

describe("DeleteAccountPage, an account without a password (D51)", () => {
  it("offers Google and the email link, and no password field", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    renderPage();

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Email me a link instead" })).toBeInTheDocument();
    expect(screen.queryByLabelText(/your password/i)).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /delete my account/i })).not.toBeInTheDocument();
    // Nothing is asked of the server until the person chooses.
    expect(nonceBodies).toHaveLength(0);
    expect(linkBodies).toHaveLength(0);
  });

  it("an account created before sign-in methods were recorded is still offered Google", async () => {
    server.use(myAccount(UNRECORDED_ACCOUNT));
    renderPage();
    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
  });

  it("an Apple account is offered the email link only", async () => {
    server.use(myAccount(APPLE_ACCOUNT));
    renderPage();

    expect(await screen.findByRole("button", { name: "Email me a link" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /confirm with google/i })).not.toBeInTheDocument();
    expect(screen.getByText(/confirm with a link we email you/i)).toBeInTheDocument();
  });

  it("Confirm with Google: a nonce for this action starts Google, the token deletes after the final dialog", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    const store = renderPage();

    await user.click(await screen.findByRole("button", { name: "Confirm with Google" }));
    const google = await screen.findByRole("button", { name: "Google stub" });
    expect(nonceBodies).toEqual([{ action: "delete-account" }]);
    expect(google).toHaveAttribute("data-nonce", "nonce-1");

    await user.click(google);
    expect(await screen.findByText(/confirmed with google/i)).toBeInTheDocument();
    // Still nothing deleted: the final dialog comes first.
    expect(deleteBodies).toHaveLength(0);

    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Home page")).toBeInTheDocument();
    expect(deleteBodies).toEqual([{ googleIdToken: "google-id-token" }]);
    expect(store.getState().auth.token).toBeNull();
  });

  it("Email me a link: asks for a link for this action and says to check the inbox", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Email me a link instead" }));

    expect(await screen.findByText(/check your inbox: the link works for 30 minutes\./i)).toBeInTheDocument();
    expect(linkBodies).toEqual([{ action: "delete-account" }]);
    expect(screen.getByRole("button", { name: "Send another link" })).toBeInTheDocument();
    expect(deleteBodies).toHaveLength(0);
  });

  it("opening the emailed link shows the final step and sends its token", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    const store = renderPage("/account/delete?confirm=link-token-1");

    expect(await screen.findByText(/you opened the link from your email/i)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Confirm with Google" })).not.toBeInTheDocument();
    expect(deleteBodies).toHaveLength(0);

    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Home page")).toBeInTheDocument();
    expect(deleteBodies).toEqual([{ confirmationToken: "link-token-1" }]);
    expect(store.getState().auth.token).toBeNull();
  });

  it("cancelling the final dialog sends nothing and keeps the link usable", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT));
    const user = userEvent.setup();
    renderPage("/account/delete?confirm=link-token-1");

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /keep my account/i }));

    expect(deleteBodies).toHaveLength(0);
    expect(screen.getByTestId("location")).toHaveTextContent("/account/delete?confirm=link-token-1");
  });

  it("a refused confirmation shows the one generic message, forgets the token and asks to confirm again", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/account/delete`, () => refusal(422, GENERIC_FAILURE)));
    const user = userEvent.setup();
    renderPage("/account/delete?confirm=used-token");

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    // Back at the first step, with the message there.
    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(GENERIC_FAILURE)).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/delete$/);
    expect(screen.queryByText("Home page")).not.toBeInTheDocument();
  });

  it("a link that belongs to another account says so (404) and is dropped", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/account/delete`, () => refusal(404, "Not found.")));
    const user = userEvent.setup();
    renderPage("/account/delete?confirm=someone-elses");

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
    expect(screen.getByText(/this link was sent to another account/i)).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/account\/delete$/);
  });

  it("too many failed confirmations shows the lockout message", async () => {
    server.use(
      myAccount(GOOGLE_ACCOUNT),
      http.post(`${API}/account/delete`, () => refusal(429, "Too many attempts. Try again in 15 minutes.")),
    );
    const user = userEvent.setup();
    renderPage("/account/delete?confirm=link-token-1");

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Too many attempts. Try again in 15 minutes.")).toBeInTheDocument();
    expect(screen.queryByText("Home page")).not.toBeInTheDocument();
  });

  it("asking for too many links shows the server's limit message", async () => {
    server.use(
      myAccount(GOOGLE_ACCOUNT),
      http.post(`${API}/account/action-links`, () =>
        refusal(429, "You've asked for several links. Use the newest one, or try again in an hour.")),
    );
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Email me a link instead" }));

    expect(await screen.findByText(/you've asked for several links/i)).toBeInTheDocument();
    expect(screen.queryByText(/check your inbox/i)).not.toBeInTheDocument();
  });

  it("says so when Google confirmation can't start", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/account/reauth/nonce`, () => refusal(500, "Server error.")));
    const user = userEvent.setup();
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Confirm with Google" }));

    expect(await screen.findByText(/google confirmation couldn't start/i)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Google stub" })).not.toBeInTheDocument();
  });

  it("a server error keeps the confirmation and shows the plain failure message", async () => {
    server.use(myAccount(GOOGLE_ACCOUNT), http.post(`${API}/account/delete`, () => refusal(500, "Boom.")));
    const user = userEvent.setup();
    renderPage("/account/delete?confirm=link-token-1");

    await user.click(await screen.findByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Your account could not be deleted. Please try again.")).toBeInTheDocument();
    expect(screen.getByTestId("location")).toHaveTextContent("?confirm=link-token-1");
  });
});

describe("DeleteAccountPage behind the account guard", () => {
  function HomeProbe() {
    return <p>{useAppSelector((s) => s.auth.role) ? "Home, signed in" : "Home, signed out"}</p>;
  }

  // The app's shape: a data router, the real guard round the page, and pages that load on their first visit. The guard
  // answers a sign-out with its own redirect to the sign-in page, which used to win over the way home.
  it("ends on the home page, signed out, not on the sign-in page", async () => {
    const user = userEvent.setup();
    const store = makeAccountStore();
    store.dispatch(setCredentials({
      token: "t", refreshToken: null, role: Role.Listener,
      user: { id: "u1", email: "lena@example.com" },
    }));
    const router = createMemoryRouter([
      { path: "/", lazy: () => Promise.resolve({ element: <HomeProbe /> }) },
      { path: "/login", lazy: () => Promise.resolve({ element: <p>Sign-in page</p> }) },
      {
        element: <RoleGuard allowedRoles={[Role.Listener]} />,
        children: [{ path: "/account/delete", element: <DeleteAccountPage /> }],
      },
    ], { initialEntries: ["/account/delete"] });
    render(<Provider store={store}><RouterProvider router={router} /></Provider>);

    await user.type(await screen.findByLabelText(/your password/i), "Password1!");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    await waitFor(() => expect(store.getState().auth.role).toBeNull());
    await waitFor(() => expect(router.state.navigation.state).toBe("idle"));
    expect(await screen.findByText("Home, signed out")).toBeInTheDocument();
    // Any redirect still on its way has had time to land.
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(router.state.location.pathname + router.state.location.search).toBe("/");
    expect(screen.queryByText("Sign-in page")).not.toBeInTheDocument();
    expect(deleteBodies).toEqual([{ password: "Password1!" }]);
  });
});

describe("DeleteAccountPage, loading the account", () => {
  it("offers a retry when the account can't be loaded, and neither confirmation", async () => {
    let calls = 0;
    server.use(
      http.get(`${API}/account/me`, () => {
        calls += 1;
        return calls === 1 ? refusal(500, "Boom.") : HttpResponse.json(GOOGLE_ACCOUNT);
      }),
    );
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByText(/we couldn't load your account/i)).toBeInTheDocument();
    expect(screen.queryByLabelText(/your password/i)).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Confirm with Google" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByRole("button", { name: "Confirm with Google" })).toBeInTheDocument();
  });
});
