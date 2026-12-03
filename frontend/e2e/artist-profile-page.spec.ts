import { test, expect, type Page } from "@playwright/test";
import { ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LANDING, artistFixture, mockApiFallback, loginAs } from "./helpers";

// Real-browser coverage for the creator profile page (`/artists/:id`), which jsdom cannot give us:
// the page used to render its own sticky <header> + `min-h-screen` root inside a layout that
// already provides both, so scroll, stacking order and document height only misbehave under real
// CSS. Runs under both layouts that may manage a profile since P2: an admin viewing a creator, and the creator on
// their own profile (the template's studio owner managed every artist; the server no longer allows that).

const ARTIST = artistFixture();

async function mockArtist(page: Page) {
  // D16 cleared React Router's saved scroll positions here: every fresh document load was keyed "default", so page.goto
  // after signing in restored the sign-in page's position. SF7 (D29) keys fresh loads by path, so no workaround.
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
      // About the layout shell, not the cookie banner: while the banner shows, SF8 (D29) pads the page by its height on
      // purpose, so content within that height of the bottom can be scrolled clear of it.
      await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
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

// SF8 (D29): with the cookie banner up (no consent yet), the bottom of the tall edit form can be scrolled clear of it
// and a control focused by keyboard isn't hidden under it (WCAG 2.4.11). D16 found Save Changes covered at 720 px.
test("the cookie banner never covers the profile form's Save Changes at 720 px", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await openAsCreator(page);
  const banner = page.getByRole("region", { name: "Cookie consent" });
  await expect(banner).toBeVisible();
  await page.getByRole("button", { name: "Edit" }).click();
  const save = page.getByRole("button", { name: /save changes/i });

  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  const bannerTop = (await banner.boundingBox())!.y;
  expect((await save.boundingBox())!.y + (await save.boundingBox())!.height).toBeLessThanOrEqual(bannerTop);

  // Keyboard: back to the top, then Tab from the bio field to Save Changes; the browser scrolls it into view above the banner.
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.getByLabel("Bio").focus();
  await page.keyboard.press("Tab");
  await expect(save).toBeFocused();
  const box = (await save.boundingBox())!;
  expect(box.y + box.height).toBeLessThanOrEqual((await banner.boundingBox())!.y);
});
