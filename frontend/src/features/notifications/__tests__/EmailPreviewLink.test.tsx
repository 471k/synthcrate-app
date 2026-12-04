import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse, delay } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import notificationsReducer from "@/features/notifications/notificationsSlice";
import { notificationsApi } from "@/features/notifications/notificationsApi";
import { NotificationLogListPage } from "@/features/notifications/components/NotificationLogListPage";
import { emailPreviewState } from "@/features/notifications/emailPreview";
import type { NotificationLogResponse } from "@/features/notifications/notification.types";

// D32 (PD49, EP5): opening an email asks for a single-use link and loads the preview through it in a sandboxed frame;
// without a link (503, network error) the stored HTML is shown inline with a note; a missing email says so.

const EMAIL: NotificationLogResponse = {
  id: "log-001", recipientId: "11111111-2222-3333-4444-555555555555", recipientName: "Rafaela Costa", channel: "Email",
  subject: "Your track is live", body: "<html><body><p>Night Drive is live.</p></body></html>",
  sentAt: "2026-12-03T10:00:00Z", isSuccess: true, createdAt: "2026-12-03T10:00:00Z",
};
const SMS: NotificationLogResponse = { ...EMAIL, id: "log-002", channel: "Sms", subject: null, body: "Your code is 123456." };
const LINK_URL = (n: number) => `/api/v1/notifications/log-001/preview?t=token-${n}`;

let linkRequests = 0;
const server = setupServer(
  http.get("http://localhost/api/v1/notifications", () => HttpResponse.json([EMAIL, SMS])),
  http.post("http://localhost/api/v1/notifications/:id/preview-link", () => {
    linkRequests += 1;
    return HttpResponse.json({ url: LINK_URL(linkRequests), expiresAt: "2026-12-04T00:01:00Z" });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); linkRequests = 0; });
afterAll(() => server.close());

const AUTH = {
  user: { id: "u1", email: "rafaela@example.com" }, token: "fake-token", refreshToken: null, role: "creator",
  pendingReferralCode: null,
} as unknown as ReturnType<typeof authReducer>;

function renderPage() {
  const store = configureStore({
    reducer: {
      auth: authReducer,
      notifications: notificationsReducer,
      [notificationsApi.reducerPath]: notificationsApi.reducer,
    },
    middleware: (gd) => gd().concat(notificationsApi.middleware),
    preloadedState: { auth: AUTH },
  });
  render(
    <Provider store={store}>
      <MemoryRouter initialEntries={["/notifications"]}>
        <Routes>
          <Route path="/notifications" element={<NotificationLogListPage />} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

async function openEmail(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: /open notification.*Your track is live/i }));
  return screen.findByRole("dialog");
}

describe("email preview through a signed link", () => {
  it("shows a loading state while the link is fetched", async () => {
    server.use(http.post("http://localhost/api/v1/notifications/:id/preview-link", async () => {
      await delay("infinite");
      return HttpResponse.json({});
    }));
    const user = userEvent.setup();
    renderPage();
    const dialog = await openEmail(user);

    expect(within(dialog).getByRole("status")).toHaveTextContent("Loading the email…");
    expect(within(dialog).queryByTestId("email-body-iframe")).not.toBeInTheDocument();
  });

  it("loads the preview from the returned link in a frame with no scripts and no same origin", async () => {
    const user = userEvent.setup();
    renderPage();
    const dialog = await openEmail(user);

    const frame = await within(dialog).findByTitle("Email preview");
    expect(frame).toHaveAttribute("src", LINK_URL(1));
    expect(frame).not.toHaveAttribute("srcdoc");
    const sandbox = (frame.getAttribute("sandbox") ?? "").split(/\s+/).filter(Boolean);
    expect(sandbox).toEqual(["allow-top-navigation-by-user-activation"]);
    expect(within(dialog).queryByText("Showing a simplified preview.")).not.toBeInTheDocument();
  });

  it("falls back to the stored HTML with a note when previews aren't available (503)", async () => {
    server.use(http.post("http://localhost/api/v1/notifications/:id/preview-link", () =>
      HttpResponse.json({ status: 503, message: "Email previews aren't available right now." }, { status: 503 })));
    const user = userEvent.setup();
    renderPage();
    const dialog = await openEmail(user);

    expect(await within(dialog).findByText("Showing a simplified preview.")).toBeInTheDocument();
    const frame = within(dialog).getByTitle("Email body");
    expect(frame).toHaveAttribute("srcdoc", EMAIL.body);
    expect(frame).not.toHaveAttribute("src");
  });

  it("falls back the same way on a network error", async () => {
    server.use(http.post("http://localhost/api/v1/notifications/:id/preview-link", () => HttpResponse.error()));
    const user = userEvent.setup();
    renderPage();
    const dialog = await openEmail(user);

    expect(await within(dialog).findByText("Showing a simplified preview.")).toBeInTheDocument();
    expect(within(dialog).getByTitle("Email body")).toHaveAttribute("srcdoc", EMAIL.body);
  });

  it("says the email is no longer available on 404", async () => {
    server.use(http.post("http://localhost/api/v1/notifications/:id/preview-link", () =>
      HttpResponse.json({ status: 404, message: "Not found." }, { status: 404 })));
    const user = userEvent.setup();
    renderPage();
    const dialog = await openEmail(user);

    expect(await within(dialog).findByText("This email is no longer available.")).toBeInTheDocument();
    expect(within(dialog).queryByTestId("email-body-iframe")).not.toBeInTheDocument();
  });

  it("asks for a fresh link every time the email is opened", async () => {
    const user = userEvent.setup();
    renderPage();
    let dialog = await openEmail(user);
    expect(await within(dialog).findByTitle("Email preview")).toHaveAttribute("src", LINK_URL(1));

    await user.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    dialog = await openEmail(user);

    expect(await within(dialog).findByTitle("Email preview")).toHaveAttribute("src", LINK_URL(2));
    expect(linkRequests).toBe(2);
  });

  it("asks for no link for an SMS", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText(/Your track is live/);
    await user.click(screen.getByRole("button", { name: /open notification.*sms/i }));
    const dialog = await screen.findByRole("dialog");

    expect(within(dialog).getByText("Your code is 123456.")).toBeInTheDocument();
    expect(linkRequests).toBe(0);
  });
});

describe("emailPreviewState", () => {
  const base = { isSuccess: false, isError: false };

  it("treats a result for another email, or none yet, as loading", () => {
    expect(emailPreviewState({ ...base, isSuccess: true, data: { url: "/x", expiresAt: "" }, originalArgs: "other" }, "log-001"))
      .toEqual({ kind: "loading" });
    expect(emailPreviewState(base, "log-001")).toEqual({ kind: "loading" });
    expect(emailPreviewState(base, undefined)).toEqual({ kind: "loading" });
  });

  it("maps success, 404 and any other error", () => {
    expect(emailPreviewState({ ...base, isSuccess: true, data: { url: "/x", expiresAt: "" }, originalArgs: "a" }, "a"))
      .toEqual({ kind: "link", url: "/x" });
    expect(emailPreviewState({ ...base, isError: true, error: { status: 404 }, originalArgs: "a" }, "a")).toEqual({ kind: "notFound" });
    expect(emailPreviewState({ ...base, isError: true, error: { status: 503 }, originalArgs: "a" }, "a")).toEqual({ kind: "fallback" });
    expect(emailPreviewState({ ...base, isError: true, error: { status: "FETCH_ERROR" }, originalArgs: "a" }, "a")).toEqual({ kind: "fallback" });
  });
});
