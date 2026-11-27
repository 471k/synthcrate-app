import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import authReducer from "@/features/auth/authSlice";
import { ContactPage } from "../components/ContactPage";

function renderPage() {
  const store = configureStore({ reducer: { auth: authReducer } });
  return render(
    <Provider store={store}>
      <MemoryRouter>
        <ContactPage />
      </MemoryRouter>
    </Provider>,
  );
}

describe("ContactPage", () => {
  afterEach(() => vi.unstubAllEnvs());

  it("links to the configured contact address", () => {
    vi.stubEnv("VITE_CONTACT_EMAIL", "help@example.test");
    renderPage();
    expect(screen.getByRole("link", { name: "help@example.test" })).toHaveAttribute("href", "mailto:help@example.test");
  });

  it("says no address is set when none is configured", () => {
    vi.stubEnv("VITE_CONTACT_EMAIL", "");
    renderPage();
    expect(screen.getByText("A contact address has not been set up yet.")).toBeInTheDocument();
  });
});
