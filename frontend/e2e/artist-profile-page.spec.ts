import { test, expect, type Page } from "@playwright/test";
import { ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LANDING, artistFixture, mockApiFallback, loginAs } from "./helpers";

// Real-browser coverage for the creator profile page (`/artists/:id`), which jsdom cannot give us:
// the page used to render its own sticky <header> + `min-h-screen` root inside a layout that
// already provides both, so scroll, stacking order and document height only misbehave under real
// CSS. Runs under both layouts that may manage a profile since P2: an admin viewing a creator, and the creator on
// their own profile (the template's studio owner managed every artist; the server no longer allows that).

const ARTIST = artistFixture();

async function mockArtist(page: Page) {
  // React Router's ScrollRestoration keys every fresh document load as "default", so page.goto after signing in
  // restored the scroll position the sign-in page had (D16 found this once the profile grew taller than 420px). These
  // checks are about the layout from the top of the page, so each document starts with no saved positions.
  await page.addInitScript(() => sessionStorage.removeItem("react-router-scroll-positions"));
  await mockApiFallback(page);
  const json = (body: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (route) => route.fulfill(json(ARTIST)));
  await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(ARTIST)));
}

async function openAsAdmin(page: Page, search = "") {
  await mockArtist(page);
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto(`/artists/${ARTIST_ID}${search}`);
  await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
}

async function openAsCreator(page: Page, search = "") {
  await mockArtist(page);
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto(`/artists/${ARTIST_ID}${search}`);
  await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
}

const LAYOUTS: ReadonlyArray<{ name: string; open: (page: Page, search?: string) => Promise<void> }> = [
  { name: "AdminLayout (admin viewing a creator)", open: openAsAdmin },
  { name: "ArtistLayout (creator on their own profile)", open: openAsCreator },
];

for (const layout of LAYOUTS) {
  test.describe(layout.name, () => {
    test("renders exactly one header and Edit is never hidden behind it", async ({ page }) => {
      await page.setViewportSize({ width: 1280, height: 420 });
      await layout.open(page);

      // The layout's header is the only <header>; the page no longer renders a nested one.
      await expect(page.locator("header")).toHaveCount(1);

      const edit = page.getByRole("button", { name: "Edit" });
      await expect(edit).toBeInViewport();
      await edit.click({ trial: true });

      // Scroll to the very bottom and back: Edit must be reachable, not pinned under the app header.
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      await edit.scrollIntoViewIfNeeded();
      await edit.click({ trial: true });
    });

    test("short content does not create a phantom vertical scrollbar", async ({ page }) => {
      await page.setViewportSize({ width: 1280, height: 1000 });
      await layout.open(page);

      const overflow = await page.evaluate(
        () => document.documentElement.scrollHeight - document.documentElement.clientHeight,
      );
      expect(overflow).toBeLessThanOrEqual(1);
    });

    test("?tab=social deep link lands on Social and survives a refresh", async ({ page }) => {
      await layout.open(page, "?tab=social");
      await expect(page.getByRole("tab", { name: "Social" })).toHaveAttribute("aria-selected", "true");

      await page.reload();
      await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
      await expect(page.getByRole("tab", { name: "Social" })).toHaveAttribute("aria-selected", "true");
    });

    test("at 375px every tab is reachable, the active tab is in view and the page does not scroll sideways", async ({ page }) => {
      await page.setViewportSize({ width: 375, height: 800 });
      await layout.open(page);

      for (const name of ["Profile", "Social"]) {
        const tab = page.getByRole("tab", { name });
        await tab.scrollIntoViewIfNeeded();
        await tab.click();
        await expect(tab).toHaveAttribute("aria-selected", "true");
      }

      // Selected tab (Social, the last one) is fully inside the viewport once the strip scrolls it in.
      await expect
        .poll(async () => {
          const box = await page.getByRole("tab", { name: "Social" }).boundingBox();
          return box !== null && box.x >= 0 && box.x + box.width <= 375;
        })
        .toBe(true);

      // Nothing scrolls the page sideways — only the tab strip scrolls, inside itself.
      const sideways = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(sideways).toBeLessThanOrEqual(0);
    });
  });
}
