import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";

import authReducer from "@/features/auth/authSlice";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";

function renderLayout(width?: "narrow" | "wide") {
  const store = configureStore({ reducer: { auth: authReducer } });
  return render(
    <Provider store={store}>
      <MemoryRouter>
        <PublicCatalogLayout width={width}>
          <p>Catalog content</p>
        </PublicCatalogLayout>
      </MemoryRouter>
    </Provider>,
  );
}

describe("PublicCatalogLayout (UX1, UX7)", () => {
  it("renders the header, main and footer, and does not set data-theme itself (UX7: AppThemeScope does)", () => {
    const { container } = renderLayout();
    expect(container.querySelectorAll("[data-theme]")).toHaveLength(0);
    const scope = container.firstElementChild as HTMLElement;
    expect(scope).toHaveClass("bg-background");
    expect(scope.querySelector("header")).not.toBeNull();
    const main = scope.querySelector("main#main-content");
    expect(main).not.toBeNull();
    expect(main).toContainElement(screen.getByText("Catalog content"));
    expect(scope.querySelector("footer")).not.toBeNull();
  });

  it("uses the reading width by default and the wide width when asked", () => {
    const narrow = renderLayout();
    expect(narrow.container.querySelector("main")).toHaveClass("max-w-3xl");
    narrow.unmount();
    const wide = renderLayout("wide");
    expect(wide.container.querySelector("main")).toHaveClass("max-w-6xl");
  });
});
