import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";

// D64: the user manual (a static page outside the app) in the site's colours, dark for everyone (PD162). Its text is the
// Help articles' (helpContent.ts); this checks what the page does and how it looks.
const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const MANUAL = "/user-manual/index.html";
const colours = (page: Page) => page.evaluate(() => {
  const s = getComputedStyle(document.body);
  return { background: s.backgroundColor, text: s.color };
});

test("is dark on every device, has no theme button, and forgets an old choice", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("manualTheme", "light"));
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    await page.goto(MANUAL);
    expect(await colours(page)).toEqual({ background: "rgb(19, 19, 20)", text: "rgb(241, 241, 242)" });
  }
  await expect(page.getByRole("button", { name: /theme/i })).toHaveCount(0);
  expect(await page.evaluate(() => localStorage.getItem("manualTheme"))).toBeNull();
});

test("passes axe at 1280 and 360, with each role open and with the search open", async ({ page }) => {
  for (const width of [1280, 360]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto(MANUAL);
    for (const role of ["Listener", "Creator", "Admin", "Everyone"]) {
      await page.getByRole("tab", { name: role }).click();
      const results = await new AxeBuilder({ page }).include("#topbar").include("#sidebar").withTags(WCAG_TAGS).analyze();
      expect(results.violations.map((v) => `${v.id} ${v.nodes.length}`), `${role} at ${width}`).toEqual([]);
    }
    expect((await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze()).violations.map((v) => `${v.id} ${v.nodes[0].target}`)).toEqual([]);
    await page.getByRole("button", { name: "Search manual" }).click();
    expect((await new AxeBuilder({ page }).include("#search-modal").withTags(WCAG_TAGS).analyze()).violations.map((v) => `${v.id} ${v.nodes[0].target}`)).toEqual([]);
  }
});

test("search finds a guide and opens it, and a guide's address opens it directly", async ({ page }) => {
  await page.goto(MANUAL);
  await page.keyboard.press("Control+k");
  await page.locator("#search-input").fill("play a preview");
  await page.locator("#search-results button").first().click();
  await expect(page).toHaveURL(/#listener-preview-player$/);
  await expect(page.locator("#listener-preview-player h2")).toBeInViewport();

  await page.goto("about:blank");
  await page.goto(`${MANUAL}#listener-charts`);
  await expect(page.locator("#listener-charts h2")).toBeInViewport();
  await expect(page.getByRole("tab", { name: "Listener" })).toHaveAttribute("aria-selected", "true");
});

test("printing one section prints that section alone, black on white", async ({ page }) => {
  await page.addInitScript(() => { window.print = () => {}; });
  await page.goto(MANUAL);
  await page.locator("#catalog-home").getByRole("button", { name: "Print this section" }).click();
  await page.emulateMedia({ media: "print" });
  expect(await colours(page)).toEqual({ background: "rgb(255, 255, 255)", text: "rgb(0, 0, 0)" });
  await expect(page.locator("#catalog-home")).toBeVisible();
  await expect(page.locator("#sign-in")).toBeHidden();
  await expect(page.locator("#topbar")).toBeHidden();
  const lede = await page.locator("#catalog-home .lede").evaluate((el) => getComputedStyle(el).color);
  expect(lede).toBe("rgb(51, 51, 51)");
});
