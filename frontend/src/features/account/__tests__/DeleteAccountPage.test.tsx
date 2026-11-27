import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { accountApi } from "@/features/account/accountApi";
import { DeleteAccountPage } from "@/features/account/components/DeleteAccountPage";

let deleteCalls = 0;
const server = setupServer(
  http.post("http://localhost/api/v1/account/delete", () => {
    deleteCalls += 1;
    return new HttpResponse(null, { status: 204 });
  }),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); deleteCalls = 0; });
afterAll(() => server.close());

function makeStore() {
  return configureStore({
    reducer: {
      auth:                     authReducer,
      [accountApi.reducerPath]: accountApi.reducer,
    },
    middleware: (gd) => gd().concat(accountApi.middleware),
  });
}

function renderPage(store = makeStore()) {
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={["/account/delete"]}>
        <Routes>
          <Route path="/account/delete" element={<DeleteAccountPage />} />
          <Route path="/" element={<p>Home page</p>} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
  return store;
}

describe("DeleteAccountPage", () => {
  it("says what is deleted and what stays before anything happens", () => {
    renderPage();
    expect(screen.getByText(/published tracks, releases and profile stay public/i)).toBeInTheDocument();
    expect(screen.getByText(/saved images, tour progress and notifications are deleted/i)).toBeInTheDocument();
    expect(screen.getByLabelText(/your password/i)).toBeInTheDocument();
  });

  it("requires the password", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.click(screen.getByRole("button", { name: /delete my account/i }));

    expect(await screen.findByText(/enter your password to confirm/i)).toBeInTheDocument();
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
  });

  it("cancelling the confirmation sends nothing", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/your password/i), "Password1!");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    expect(await screen.findByRole("alertdialog")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /keep my account/i }));

    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(deleteCalls).toBe(0);
  });

  it("confirming deletes, signs out and goes home", async () => {
    const user = userEvent.setup();
    const store = renderPage();

    await user.type(screen.getByLabelText(/your password/i), "Password1!");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText("Home page")).toBeInTheDocument();
    expect(deleteCalls).toBe(1);
    expect(store.getState().auth.token).toBeNull();
  });

  it("shows the server's message when the password is wrong", async () => {
    server.use(
      http.post("http://localhost/api/v1/account/delete", () =>
        HttpResponse.json({ status: 422, message: "That password isn't right, so your account was not deleted." }, { status: 422 }),
      ),
    );
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/your password/i), "wrong");
    await user.click(screen.getByRole("button", { name: /delete my account/i }));
    await user.click(await screen.findByRole("button", { name: /delete permanently/i }));

    expect(await screen.findByText(/that password isn't right/i)).toBeInTheDocument();
    expect(screen.queryByText("Home page")).not.toBeInTheDocument();
  });

  it("the confirmation is keyboard-operable", async () => {
    const user = userEvent.setup();
    renderPage();

    await user.type(screen.getByLabelText(/your password/i), "Password1!{Enter}");
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toBeInTheDocument();
    await user.keyboard("{Escape}");

    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    expect(deleteCalls).toBe(0);
  });
});
