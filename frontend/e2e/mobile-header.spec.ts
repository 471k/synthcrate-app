import { test, expect } from "@playwright/test";
import {
  ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LABEL_MANAGER_TOKEN, LANDING, LISTENER_TOKEN,
  artistFixture, mockApiFallback, loginAs,
} from "./helpers";

// The app header (logo, nav trigger, feedback/help icons, bell, user menu) used to be ~50px wider
// than a 375px phone in every role's layout, so the whole document scrolled sideways. jsdom can't see
// this — it needs real layout. Checked at 375px and at the WCAG reflow width (320px, SC 1.4.10).

// Creators and label managers are measured on a creator profile page, where their header carries the most.
// A listener's home, Discover, is a public page with its own header, so the listener is measured on an account page.
const ARTIST = artistFixture();

const ROLES: ReadonlyArray<{ name: string; token: string; email: string; landing: RegExp; path?: string; feedback: boolean }> = [
  { name: "label_manager", token: LABEL_MANAGER_TOKEN, email: "label@example.com", landing: LANDING.label_manager, path: `/artists/${ARTIST_ID}`, feedback: true },
  { name: "creator", token: CREATOR_TOKEN, email: "rafaela@example.com", landing: LANDING.creator, path: `/artists/${ARTIST_ID}`, feedback: true },
  { name: "listener", token: LISTENER_TOKEN, email: "lena@example.com", landing: LANDING.listener, path: "/account/change-password", feedback: false },
  { name: "admin", token: ADMIN_TOKEN, email: "admin@synthcrate.test", landing: LANDING.admin, feedback: false },
];

async function mockProfile(page: import("@playwright/test").Page) {
  const json = (body: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (route) => route.fulfill(json(ARTIST)));
  await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(ARTIST)));
}

for (const width of [375, 320]) {
  for (const role of ROLES) {
    test(`${role.name}: the header fits a ${width}px viewport with no sideways page scroll`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      await mockApiFallback(page);
      await mockProfile(page);
      await loginAs(page, role.token, role.email, role.landing);
      if (role.path) await page.goto(role.path);
      await expect(page.locator("header").first()).toBeVisible();

      const { overflow, headerRight } = await page.evaluate(() => {
        const header = document.querySelector("header");
        const rightmost = header
          ? Math.max(...Array.from(header.querySelectorAll("*")).map((el) => el.getBoundingClientRect().right))
          : 0;
        return {
          overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          headerRight: rightmost,
        };
      });

      expect(overflow, "document scrolls sideways").toBeLessThanOrEqual(0);
      expect(headerRight, "a header control sits past the viewport edge").toBeLessThanOrEqual(width);
    });
  }
}

// 200% text on a 390px phone overflowed every role's header in the template. Below its rem threshold
// (useHeaderFold) the header folds feedback and help into one "More" menu and drops the wordmark; the notification
// bell and the account menu stay. The text size is set
// before the app loads, as a user's own browser setting would be.
for (const textSize of ["100%", "200%"] as const) {
  for (const role of ROLES) {
    test(`${role.name} at 390px and ${textSize} text: no sideways scroll, and the header folds only when it must`, async ({ page }) => {
      await page.setViewportSize({ width: 390, height: 800 });
      await page.addInitScript((size) => {
        document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = size; });
      }, textSize);
      await mockApiFallback(page);
      await mockProfile(page);
      await loginAs(page, role.token, role.email, role.landing);
      if (role.path) await page.goto(role.path);
      const header = page.locator("header").first();
      await expect(header).toBeVisible();

      // A listener or an admin has only Help to fold, and a one-item menu saves nothing, so they never show "More".
      const folds = textSize === "200%" && role.feedback;
      const more = header.getByRole("button", { name: /^More/ });
      const help = header.getByRole("button", { name: "Open help menu" });
      if (folds) {
        await expect(more).toBeVisible();
        await expect(help).toHaveCount(0);
      } else {
        await expect(help).toBeVisible();
        await expect(more).toHaveCount(0);
      }
      // The bell and the account menu never fold.
      await expect(header.getByRole("button", { name: "User menu" })).toBeVisible();

      await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
        { message: "document scrolls sideways" }).toBeLessThanOrEqual(0);
      const headerRight = await page.evaluate(() => Math.max(
        ...Array.from(document.querySelector("header")!.querySelectorAll("*")).map((el) => el.getBoundingClientRect().right)));
      expect(headerRight, "a header control sits past the viewport edge").toBeLessThanOrEqual(390);

      if (folds) {
        // What folded is still one tap away.
        await more.click();
        await expect(page.getByRole("menuitem", { name: "Help" })).toBeVisible();
        await expect(page.getByRole("menuitem", { name: "Send feedback" })).toBeVisible();
        await page.getByRole("menuitem", { name: "Help" }).click();
        await expect(page.getByRole("dialog", { name: "Help" })).toBeVisible();
      }
    });
  }
}

// From 640px up the header has wider gaps, so a fixed rem threshold calibrated on a phone let a 768px window at
// 200% text overflow (the template measured 446px). The header also folds when its content overflows.
for (const width of [768, 1024] as const) {
  for (const role of ROLES) {
    test(`${role.name} at ${width}px and 200% text: no sideways scroll`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      await page.addInitScript(() => {
        document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = "200%"; });
      });
      await mockApiFallback(page);
      await mockProfile(page);
      await loginAs(page, role.token, role.email, role.landing);
      if (role.path) await page.goto(role.path);
      await expect(page.locator("header").first()).toBeVisible();
      await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
        { message: "document scrolls sideways" }).toBeLessThanOrEqual(0);
      // The bell and the account menu never fold.
      await expect(page.locator("header").first().getByRole("button", { name: "User menu" })).toBeVisible();
    });
  }
}
