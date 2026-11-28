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

  // UX9 (2026-11-28): the tattoo product's statements were removed from both legal pages; the structure stays and
  // emptied sections say they are pending legal review.
  const TATTOO = /tattoo|studio|booking|deposit|consent form|body.?map|appointment/i;

  it("Privacy Policy keeps its six sections and the banner, with no tattoo-product statements", () => {
    renderPublic(<PrivacyPolicyPage />);
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "1. Personal data we collect",
      "2. Purposes and legal basis",
      "3. Data retention",
      "4. Sub-processors",
      "5. Your rights",
      "6. Controller and contact",
    ]);
    expect(screen.getAllByText("[Pending legal review.]")).toHaveLength(2);
    expect(screen.getByText(/\[LAWYER REVIEW REQUIRED\]/i)).toBeInTheDocument();
    expect(screen.queryByText(/Twilio|POK|Instagram/)).not.toBeInTheDocument();
    expect(document.querySelector("main")?.textContent ?? document.body.textContent ?? "").not.toMatch(TATTOO);
  });

  it("Terms of Service drops the bookings section and renumbers, with no tattoo-product statements", () => {
    renderPublic(<TermsOfServicePage />);
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "1. The service",
      "2. Accounts and eligibility",
      "3. Acceptable use",
      "4. Liability and changes",
    ]);
    expect(screen.getByText("[Pending legal review: a description of the SynthCrate music catalog service.]")).toBeInTheDocument();
    expect(screen.getByText(/\[LAWYER REVIEW REQUIRED\]/i)).toBeInTheDocument();
    expect(document.querySelector("main")?.textContent ?? document.body.textContent ?? "").not.toMatch(TATTOO);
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
