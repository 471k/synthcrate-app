import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, fireEvent, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter, useLocation } from "react-router-dom";
import { configureStore } from "@reduxjs/toolkit";

import authReducer from "@/features/auth/authSlice";
import { PublicPageHeader } from "@/features/public/components/PublicPageHeader";
import { getRoleRedirectPath } from "@/app/router";
import { Role } from "@/shared/types/roles";

// D26: the fold is measured layout (jsdom has none), so the hook is mocked to folded or not.
const fold = vi.hoisted(() => ({ folded: false }));
vi.mock("@/shared/hooks/useHeaderFold", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/shared/hooks/useHeaderFold")>();
  return { ...actual, useHeaderFold: () => ({ ref: { current: null }, folded: fold.folded }) };
});
afterEach(() => { fold.folded = false; });

// ── Helpers ────────────────────────────────────────────────────────────────────

function makeStore(token: string | null, role: Role | null = null) {
  return configureStore({
    reducer: { auth: authReducer },
    preloadedState: {
      auth: {
        user: token ? { id: "u-001", email: "test@example.com" } : null,
        token,
        role,
        refreshToken: null,
        pendingReferralCode: null,
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
      } as any,
    },
  });
}

function renderHeader(token: string | null = null, role: Role | null = null, path = "/") {
  render(
    <Provider store={makeStore(token, role)}>
      <MemoryRouter initialEntries={[path]}>
        <PublicPageHeader />
      </MemoryRouter>
    </Provider>,
  );
}

/** A link's accessible name: its aria-label (the icon-only search link) or its text. */
const linkName = (a: HTMLAnchorElement) => a.getAttribute("aria-label") ?? a.textContent;

function LocationProbe() {
  const location = useLocation();
  return <p data-testid="location">{location.pathname + location.search}</p>;
}

function renderHeaderWithProbe(path: string) {
  render(
    <Provider store={makeStore(null, null)}>
      <MemoryRouter initialEntries={[path]}>
        <PublicPageHeader />
        <LocationProbe />
      </MemoryRouter>
    </Provider>,
  );
}

// ── Tests ──────────────────────────────────────────────────────────────────────

describe("PublicPageHeader", () => {
  describe("logged-out state", () => {
    it("renders the brand mark, named 'SynthCrate home', linking to / (UX2)", () => {
      renderHeader(null);
      const brand = screen.getByRole("link", { name: "SynthCrate home" });
      expect(brand).toHaveAttribute("href", "/");
    });

    it("shows the S monogram, not the old pen icon, in the brand mark (UX6)", () => {
      renderHeader(null);
      const brand = screen.getByRole("link", { name: "SynthCrate home" });
      expect(brand.querySelector("svg")).toBeNull();
      const monogram = Array.from(brand.querySelectorAll("span")).find((s) => s.textContent === "S");
      expect(monogram).toBeDefined();
      expect(monogram).toHaveAttribute("aria-hidden", "true");
    });

    it("switches from the monogram to the wordmark at one breakpoint, so one mark shows at every width (N27)", () => {
      renderHeader(null);
      const brand = screen.getByRole("link", { name: "SynthCrate home" });
      const [monogram, wordmark] = Array.from(brand.querySelectorAll("span"));
      expect(monogram).toHaveTextContent(/^S$/);
      expect(monogram).toHaveClass("min-[400px]:hidden");
      expect(wordmark).toHaveTextContent(/^SynthCrate$/);
      expect(wordmark).toHaveClass("max-[400px]:hidden");
    });

    it("renders 'Sign in' link pointing to /login", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /sign in/i })).toHaveAttribute("href", "/login");
    });

    it("renders 'Sign up' link pointing to /register", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /sign up/i })).toHaveAttribute(
        "href",
        "/register",
      );
    });

    it("renders 'For creators' link pointing to /creator-register (was 'Register studio')", () => {
      renderHeader(null);
      expect(screen.getByRole("link", { name: /for creators/i })).toHaveAttribute(
        "href",
        "/creator-register",
      );
    });

    it("has no 'studio' text anywhere", () => {
      renderHeader(null);
      expect(screen.getByRole("banner").textContent ?? "").not.toMatch(/studio/i);
      for (const link of screen.getAllByRole("link")) {
        expect(link.getAttribute("aria-label") ?? "").not.toMatch(/studio/i);
      }
    });

    it("does not render the initials avatar button", () => {
      renderHeader(null);
      expect(screen.queryByRole("button", { name: /account menu/i })).not.toBeInTheDocument();
    });
  });

  describe("logged-in state", () => {
    it("renders the initials avatar button", () => {
      renderHeader("fake-token");
      expect(screen.getByRole("button", { name: /account menu/i })).toBeInTheDocument();
    });

    it("does not render 'Sign in', 'Sign up', or 'For creators' links", () => {
      renderHeader("fake-token");
      expect(screen.queryByRole("link", { name: /^sign in$/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: /^sign up$/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: /for creators/i })).not.toBeInTheDocument();
    });

    it("clicking the avatar opens the dropdown menu", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
    });

    it("dropdown contains a 'Dashboard' link", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menuitem", { name: /dashboard/i })).toBeInTheDocument();
    });

    // UX9 (2026-11-28): "Book appointment" (/book) and "Saved" (/saved) pointed at pages that no longer exist.
    it("dropdown has no 'Book appointment' or 'Saved' item", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.queryByRole("menuitem", { name: /book appointment/i })).not.toBeInTheDocument();
      expect(screen.queryByRole("menuitem", { name: /^saved$/i })).not.toBeInTheDocument();
    });

    it("dropdown contains a 'Sign out' button", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menuitem", { name: /sign out/i })).toBeInTheDocument();
    });

    it("clicking outside the dropdown closes it", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
      fireEvent.mouseDown(document.body);
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
    });

    it("pressing Escape closes the dropdown", () => {
      renderHeader("fake-token");
      const avatarButton = screen.getByRole("button", { name: /account menu/i });
      fireEvent.click(avatarButton);
      expect(avatarButton).toHaveAttribute("aria-expanded", "true");
      fireEvent.keyDown(document, { key: "Escape" });
      expect(avatarButton).toHaveAttribute("aria-expanded", "false");
    });
  });

  describe("accessibility", () => {
    it("header element has aria-label='Site header'", () => {
      renderHeader(null);
      expect(screen.getByLabelText("Site header")).toBeInTheDocument();
    });

    it("nav has aria-label='Site navigation'", () => {
      renderHeader(null);
      expect(screen.getByLabelText("Site navigation")).toBeInTheDocument();
    });

    it("dropdown has role='menu' and aria-label='Account options'", () => {
      renderHeader("fake-token");
      fireEvent.click(screen.getByRole("button", { name: /account menu/i }));
      expect(screen.getByRole("menu", { name: /account options/i })).toBeInTheDocument();
    });
  });

  describe("current section and targets (D24 DP9)", () => {
    const nav = () => screen.getByRole("navigation", { name: "Site navigation" });

    it("marks Discover as the current page on /discover, and nothing else", () => {
      renderHeader(null, null, "/discover");
      expect(screen.getByRole("link", { name: "Discover" })).toHaveAttribute("aria-current", "page");
      expect(screen.getByRole("link", { name: "Discover" })).toHaveClass("font-medium", "text-foreground");
      expect(screen.getByRole("button", { name: "Charts" })).not.toHaveAttribute("aria-current");
    });

    it("marks Charts as the current section on any chart, a genre's too (D64: a menu, so \"true\", not \"page\")", () => {
      for (const path of ["/charts/hype", "/charts/top-100", "/charts/genre-top-100?genre=house"]) {
        renderHeader(null, null, path);
        expect(screen.getByRole("button", { name: "Charts" }), path).toHaveAttribute("aria-current", "true");
        expect(screen.getByRole("link", { name: "Discover" })).not.toHaveAttribute("aria-current");
        cleanup();
      }
    });

    it("marks no link on other pages", () => {
      for (const path of ["/", "/track/night-drive", "/genre/house", "/chartsx"]) {
        renderHeader(null, null, path);
        expect(nav().querySelectorAll("[aria-current]"), path).toHaveLength(0);
        cleanup();
      }
    });

    it("gives every header control a 44 px target, 14 px text from 400 px (12 px below) and the focus ring", () => {
      renderHeader(null, null, "/discover");
      const links = Array.from(nav().querySelectorAll("a"));
      expect(links.map(linkName)).toEqual(["Search", "Discover", "Sign in", "Sign up", "For creators"]);
      expect(screen.getByRole("button", { name: "Site menu" })).toHaveClass("min-h-11", "min-w-11");
      for (const a of [...links, screen.getByRole("button", { name: "Charts" })]) {
        expect(a, a.textContent ?? "").toHaveClass("min-h-11", "text-xs", "min-[400px]:text-sm", "focus-visible:ring-2", "focus-visible:ring-ring", "focus-visible:outline-none");
      }
      expect(screen.getByRole("link", { name: "SynthCrate home" })).toHaveClass("focus-visible:ring-2");
    });

    it("signed out, hides Charts below sm, where the Menu has the charts (risk-areas P8, D69)", () => {
      renderHeader(null, null, "/discover");
      expect(screen.getByRole("button", { name: "Charts" })).toHaveClass("hidden", "sm:inline-flex");
    });

    it("signed in, shows Charts on a phone too, unless the row is narrow (D69, PP4)", () => {
      renderHeader("fake-token", null, "/discover");
      const charts = screen.getByRole("button", { name: "Charts" });
      expect(charts).not.toHaveClass("hidden");
      expect(charts).toHaveClass("inline-flex");
      cleanup();
      fold.folded = true;
      renderHeader("fake-token", null, "/discover");
      expect(screen.getByRole("button", { name: "Charts" })).toHaveClass("hidden", "sm:inline-flex");
    });

    it("makes the account button 44 px around the 32 px initials circle", () => {
      renderHeader("fake-token", null, "/discover");
      const button = screen.getByRole("button", { name: "Account menu" });
      expect(button).toHaveClass("h-11", "w-11", "focus-visible:ring-2");
      const circle = button.querySelector("span");
      expect(circle).toHaveClass("h-8", "w-8", "rounded-full");
      expect(circle).toHaveTextContent(/^T$/);
    });
  });
});

describe("PublicPageHeader (D48: contained row, nav indicator, account menu)", () => {
  const openMenu = () => {
    fireEvent.click(screen.getByRole("button", { name: "Account menu" }));
    return screen.getByRole("menu", { name: "Account options" });
  };

  it("contains the inner row at the page content's max width, and keeps the header itself full width (PD92)", () => {
    renderHeader(null, null, "/discover");
    const row = screen.getByTestId("public-header-row");
    expect(row).toHaveClass("mx-auto", "w-full", "max-w-6xl", "px-4", "py-1.5", "flex", "items-center", "justify-between");
    const header = screen.getByRole("banner", { name: "Site header" });
    expect(row.parentElement).toBe(header);
    expect(header).toHaveClass("sticky", "top-0", "border-b");
    expect(header.className).not.toMatch(/max-w-|mx-auto/);
    expect(row).toContainElement(screen.getByRole("link", { name: "SynthCrate home" }));
    expect(row).toContainElement(screen.getByRole("navigation", { name: "Site navigation" }));
  });

  it("gives the current section a 2 px line in the primary colour, inside its 44 px link, and no other link (DA7)", () => {
    const INDICATOR = ["relative", "after:absolute", "after:inset-x-2", "min-[400px]:after:inset-x-3", "after:bottom-1.5", "after:h-0.5", "after:bg-primary"];
    renderHeader(null, null, "/discover");
    const discover = screen.getByRole("link", { name: "Discover" });
    expect(discover).toHaveAttribute("aria-current", "page");
    expect(discover).toHaveClass(...INDICATOR, "min-h-11", "font-medium", "text-foreground");
    for (const name of ["Sign in", "Sign up", "For creators"]) {
      expect(screen.getByRole("link", { name }).className, name).not.toContain("after:bg-primary");
    }
    expect(screen.getByRole("button", { name: "Charts" }).className).not.toContain("after:bg-primary");
    cleanup();
    renderHeader(null, null, "/charts/hype");
    expect(screen.getByRole("button", { name: "Charts" })).toHaveClass(...INDICATOR, "hidden", "sm:inline-flex");
    expect(screen.getByRole("link", { name: "Discover" }).className).not.toContain("after:bg-primary");
    cleanup();
    renderHeader(null, null, "/track/night-drive");
    expect(screen.getByRole("navigation", { name: "Site navigation" }).innerHTML).not.toContain("after:bg-primary");
  });

  it.each([Role.Listener, Role.Creator, Role.LabelManager, Role.Admin])("shows Help, linking to the user manual, in the %s account menu (DA5)", (role) => {
    renderHeader("fake-token", role, "/discover");
    const help = within(openMenu()).getByRole("menuitem", { name: "Help" });
    expect(help.tagName).toBe("A");
    expect(help).toHaveAttribute("href", "/user-manual/index.html");
  });

  it("offers a listener Account, to the Account page, instead of Dashboard (DA6; D51 closes N7)", () => {
    renderHeader("fake-token", Role.Listener, "/discover");
    const menu = openMenu();
    expect(within(menu).getByRole("menuitem", { name: "Account" })).toHaveAttribute("href", "/account");
    expect(within(menu).queryByRole("menuitem", { name: "Dashboard" })).not.toBeInTheDocument();
    expect(within(menu).getAllByRole("menuitem").map((i) => i.textContent)).toEqual(["Account", "Help", "Sign out"]);
  });

  it.each([Role.Creator, Role.LabelManager, Role.Admin])("keeps Dashboard, to the role's home, for a %s", (role) => {
    renderHeader("fake-token", role, "/discover");
    const menu = openMenu();
    expect(within(menu).getByRole("menuitem", { name: "Dashboard" })).toHaveAttribute("href", getRoleRedirectPath(role));
    expect(within(menu).queryByRole("menuitem", { name: "Account" })).not.toBeInTheDocument();
    expect(within(menu).getAllByRole("menuitem").map((i) => i.textContent)).toEqual(["Dashboard", "Help", "Sign out"]);
  });

  it("closes the menu when Account or Help is chosen", () => {
    renderHeader("fake-token", Role.Listener, "/discover");
    const button = screen.getByRole("button", { name: "Account menu" });
    const help = within(openMenu()).getByRole("menuitem", { name: "Help" });
    // The link leaves the SPA for a static page; jsdom doesn't navigate, so only the menu's own handler is checked.
    help.addEventListener("click", (e) => e.preventDefault());
    fireEvent.click(help);
    expect(button).toHaveAttribute("aria-expanded", "false");
  });

  it("paints the initials circle from the theme's tokens, not raw violet", () => {
    renderHeader("fake-token", Role.Listener, "/discover");
    const circle = screen.getByRole("button", { name: "Account menu" }).querySelector("span");
    expect(circle).toHaveClass("bg-primary/15", "border", "text-link", "group-hover:bg-primary/25", "h-8", "w-8");
    expect(circle?.className).not.toMatch(/violet/);
    // D55: its border keeps the default --color-border; border-primary/40 measured 1.99:1 (light) once colours painted.
    expect(circle?.className).not.toMatch(/border-primary/);
  });
});

describe("PublicPageHeader fold (D26 DP15)", () => {
  const nav = () => screen.getByRole("navigation", { name: "Site navigation" });

  it("unfolded, everything is in the row from sm; below it Charts, Sign in and For creators are in the Menu (D69, PD197)", async () => {
    renderHeader(null, null, "/discover");
    expect(Array.from(nav().querySelectorAll("a")).map(linkName)).toEqual(["Search", "Discover", "Sign in", "Sign up", "For creators"]);
    // jsdom has no widths: what switches at sm is read from the classes, and e2e/phone-menu.spec.ts sees it in a browser.
    const moved = [within(nav()).getByRole("button", { name: "Charts" }), screen.getByRole("link", { name: "Sign in" }),
      screen.getByRole("link", { name: "For creators" })];
    for (const el of moved) expect(el, el.textContent ?? "").toHaveClass("hidden", "sm:inline-flex");
    for (const name of ["Discover", "Sign up"]) expect(screen.getByRole("link", { name })).not.toHaveClass("hidden");
    const trigger = screen.getByRole("button", { name: "Site menu" });
    expect(trigger).toHaveClass("sm:hidden");
    await userEvent.setup().click(trigger);
    // Sign up is in the row, so not in the menu.
    expect(within(await screen.findByRole("menu")).getAllByRole("menuitem").map((i) => i.textContent))
      .toEqual(["Top 100", "Hype", "Staff picks", "Sign in", "For creators"]);
  });

  it("marks the Menu as the current section on any chart, like the Charts button", () => {
    for (const [path, current] of [["/charts/hype", "true"], ["/charts/genre-top-100?genre=house", "true"], ["/discover", null], ["/", null]] as const) {
      renderHeader(null, null, path);
      const trigger = screen.getByRole("button", { name: "Site menu" });
      expect(trigger.getAttribute("aria-current"), path).toBe(current);
      expect(trigger.className.includes("after:bg-primary"), path).toBe(current !== null);
      cleanup();
    }
  });

  it("folded and signed out, keeps the brand and Discover, and moves the charts, Sign in, Sign up and For creators into Menu", async () => {
    fold.folded = true;
    renderHeader(null, null, "/discover");
    expect(screen.getByRole("link", { name: "SynthCrate home" })).toBeInTheDocument();
    // D53: the search link (a 44 px icon) stays too: folding saves Charts and the sign-in links, never search.
    expect(Array.from(nav().querySelectorAll("a")).map(linkName)).toEqual(["Search", "Discover"]);
    const trigger = screen.getByRole("button", { name: "Site menu" });
    expect(trigger).toHaveClass("min-h-11", "min-w-11");
    expect(trigger).not.toHaveClass("sm:hidden");
    expect(trigger).toHaveTextContent("Menu");
    await userEvent.setup().click(trigger);
    const menu = await screen.findByRole("menu");
    const items = within(menu).getAllByRole("menuitem");
    expect(items.map((i) => i.textContent)).toEqual(["Top 100", "Hype", "Staff picks", "Sign in", "Sign up", "For creators"]);
    expect(within(menu).getByRole("menuitem", { name: "Sign up" })).toHaveAttribute("href", "/register");
    expect(menu.querySelectorAll("[aria-current]")).toHaveLength(0);
  });

  it("folded, marks the open chart as the current page inside the menu", async () => {
    fold.folded = true;
    renderHeader(null, null, "/charts/hype");
    await userEvent.setup().click(screen.getByRole("button", { name: "Site menu" }));
    const menu = await screen.findByRole("menu");
    expect(within(menu).getByRole("menuitem", { name: "Hype" })).toHaveAttribute("aria-current", "page");
    expect(within(menu).getByRole("menuitem", { name: "Hype" })).toHaveAttribute("href", "/charts/hype");
    expect(menu.querySelectorAll("[aria-current]")).toHaveLength(1);
  });

  it("folded but signed in, never shows the menu and keeps Charts and the account menu", () => {
    fold.folded = true;
    renderHeader("fake-token", null, "/discover");
    expect(screen.queryByRole("button", { name: "Site menu" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Charts" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Account menu" })).toBeInTheDocument();
  });
});

describe("PublicPageHeader charts menu (D64, PD160)", () => {
  it("opens the three charts on a click, each named by its title and described by what it holds", async () => {
    renderHeader(null, null, "/discover");
    const trigger = screen.getByRole("button", { name: "Charts" });
    expect(trigger).toHaveAttribute("aria-haspopup", "menu");
    expect(trigger).toHaveAttribute("aria-expanded", "false");
    await userEvent.setup().click(trigger);
    const items = within(await screen.findByRole("menu")).getAllByRole("menuitem");
    expect(items.map((i) => i.getAttribute("href"))).toEqual(["/charts/top-100", "/charts/hype", "/charts/staff-picks"]);
    expect(items[0]).toHaveAccessibleName("Top 100");
    expect(items[0]).toHaveAccessibleDescription("The tracks the most different listeners played this week.");
    expect(items[2]).toHaveAccessibleName("Staff picks");
    for (const item of items) expect(item).not.toHaveAttribute("aria-current");
  });

  it.each(["{Enter}", " ", "{ArrowDown}"])("opens from the keyboard with %j, and Escape gives the focus back", async (key) => {
    const user = userEvent.setup();
    renderHeader(null, null, "/discover");
    const trigger = screen.getByRole("button", { name: "Charts" });
    trigger.focus();
    await user.keyboard(key);
    expect(await screen.findByRole("menu")).toBeInTheDocument();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });

  it("does not open when the pointer only passes over it", async () => {
    renderHeader(null, null, "/discover");
    await userEvent.setup().hover(screen.getByRole("button", { name: "Charts" }));
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
  });

  it("marks the open chart as the current page; a genre's chart is none of the three", async () => {
    renderHeader(null, null, "/charts/hype");
    await userEvent.setup().click(screen.getByRole("button", { name: "Charts" }));
    const menu = await screen.findByRole("menu");
    expect(within(menu).getByRole("menuitem", { name: "Hype" })).toHaveAttribute("aria-current", "page");
    expect(menu.querySelectorAll("[aria-current]")).toHaveLength(1);
    cleanup();
    renderHeader(null, null, "/charts/genre-top-100?genre=house");
    await userEvent.setup().click(screen.getByRole("button", { name: "Charts" }));
    expect((await screen.findByRole("menu")).querySelectorAll("[aria-current]")).toHaveLength(0);
  });
});

describe("PublicPageHeader search (D53, PD85)", () => {
  it("has a search box from page-lg and a 44 px search link below it, in one tour anchor", () => {
    renderHeader(null, null, "/discover");
    const anchor = document.querySelector('[data-tour="public-search"]');
    expect(anchor).not.toBeNull();
    const form = screen.getByRole("search", { name: "Site search" });
    expect(anchor).toContainElement(form);
    expect(form).toHaveClass("hidden", "page-lg:block");
    const box = within(form).getByRole("searchbox", { name: "Search" });
    expect(box).toHaveClass("h-11");
    expect(box).toHaveAttribute("maxLength", "100");
    const link = screen.getByRole("link", { name: "Search" });
    expect(anchor).toContainElement(link);
    expect(link).toHaveAttribute("href", "/search");
    expect(link).toHaveClass("min-h-11", "min-w-11");
    // Visibility class last.
    expect(link.className).toMatch(/page-lg:hidden$/);
  });

  it("opens /search with the trimmed text on Enter, and the empty search page for less than two characters", async () => {
    const user = userEvent.setup();
    renderHeaderWithProbe("/discover");
    await user.type(screen.getByRole("searchbox"), "  night drive {Enter}");
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/search\?q=night\+drive$/);
    cleanup();
    renderHeaderWithProbe("/discover");
    await user.type(screen.getByRole("searchbox"), "n{Enter}");
    expect(screen.getByTestId("location")).toHaveTextContent(/^\/search$/);
  });

  it("shows the current text on /search and marks the link as the current page", () => {
    renderHeader(null, null, "/search?q=nebula&type=tracks");
    expect(screen.getByRole("searchbox")).toHaveValue("nebula");
    expect(screen.getByRole("link", { name: "Search" })).toHaveAttribute("aria-current", "page");
  });

  it("leaves the box empty elsewhere", () => {
    renderHeader(null, null, "/discover?q=nebula");
    expect(screen.getByRole("searchbox")).toHaveValue("");
    expect(screen.getByRole("link", { name: "Search" })).not.toHaveAttribute("aria-current");
  });
});
