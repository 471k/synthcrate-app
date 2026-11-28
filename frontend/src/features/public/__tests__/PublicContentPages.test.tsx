import { describe, it, expect, afterEach, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";
import type { ReactElement } from "react";

import authReducer from "@/features/auth/authSlice";
import {
  PrivacyPolicyPage,
  TermsOfServicePage,
  RefundPolicyPage,
  ContactPage,
} from "@/features/public";

function renderPublic(ui: ReactElement) {
  const store = configureStore({
    reducer: { auth: authReducer },
    middleware: (getDefault) => getDefault().concat(),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: null, token: null, role: null, pendingReferralCode: null } as any,
    },
  });
  return render(
    <Provider store={store}>
      <MemoryRouter>{ui}</MemoryRouter>
    </Provider>,
  );
}

describe("public content pages", () => {
  afterEach(cleanup);

  it.each([
    ["Privacy", <PrivacyPolicyPage key="p" />],
    ["Terms", <TermsOfServicePage key="t" />],
    ["Refund", <RefundPolicyPage key="r" />],
    ["Contact", <ContactPage key="c" />],
  ])("%s renders with the public header and site footer and no console errors", (_name, ui) => {
    const errorSpy = vi.spyOn(console, "error").mockImplementation(() => {});
    renderPublic(ui);
    expect(screen.getByRole("banner")).toBeInTheDocument(); // PublicPageHeader
    expect(screen.getByRole("contentinfo")).toBeInTheDocument(); // SiteFooter
    expect(errorSpy).not.toHaveBeenCalled();
    errorSpy.mockRestore();
  });

  // Home (the catalog front page since UX2) reads the catalog API, so its header/footer, Explore-nav and
  // footer-duplication tests moved to HomePage.test.tsx, which mocks those reads.

  it("Privacy Policy names special-category health data and the planned payment sub-processors", () => {
    renderPublic(<PrivacyPolicyPage />);
    expect(screen.getAllByText(/special-category/i).length).toBeGreaterThan(0);
    expect(screen.getByText(/medical notes and allergies/i)).toBeInTheDocument();
    expect(screen.getByText(/Payment provider \(POK\)/i)).toBeInTheDocument();
    expect(screen.getByText(/\[LAWYER REVIEW REQUIRED\]/i)).toBeInTheDocument();
  });

  it("Refund Policy states the 48-hour default window and deposit facts from the live code", () => {
    renderPublic(<RefundPolicyPage />);
    expect(screen.getByText(/48 hours/i)).toBeInTheDocument();
    expect(screen.getByText(/refunded in full \(100%\)/i)).toBeInTheDocument();
    expect(screen.getAllByText(/the deposit is forfeited/i).length).toBeGreaterThan(0);
    // Corrected 12 Nov 2026 to match the app: charged up front, and rescheduling never costs the
    // deposit (a client simply can't self-reschedule inside the window).
    expect(screen.getByText(/charged in full when you pay it/i)).toBeInTheDocument();
    expect(screen.getByText(/moving it costs nothing/i)).toBeInTheDocument();
    expect(screen.getByText(/Inside the notice window you can.t reschedule yourself/i)).toBeInTheDocument();
    expect(screen.queryByText(/cancel or reschedule inside the notice window/i)).not.toBeInTheDocument();
    expect(screen.getByText(/refunded in full,\s+whatever the timing/i)).toBeInTheDocument();
    // Refund policy is REAL copy, so it must NOT carry the lawyer-review banner.
    expect(screen.queryByText(/\[LAWYER REVIEW REQUIRED\]/i)).not.toBeInTheDocument();
  });
});
