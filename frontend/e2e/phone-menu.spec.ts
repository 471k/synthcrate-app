import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { genreOptionsOf, LANDING, LISTENER_TOKEN, loginAs, mockApiFallback, mockGenreOptions } from "./helpers";

// D69 (PD197, PP4): below 640 px a signed-out visitor has a Menu with the three charts, Sign in and For creators; search,
// Discover and Sign up stay in the header. Signed in, Charts itself shows when it fits. Enlarged text (the folded header)
// is in public-page-breakpoints.spec.ts.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACK = {
  id: "t-0", title: "Long Form Piece", slug: "long-form", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null,
  durationMs: 200000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Ambient", genreSlug: "ambient", vocalsMode: "Instrumental", aiClassification: "FullyAi",
};
const CHART = { chartType: "OverallTop100", genreSlug: null, periodStart: "2026-12-14", periodEnd: "2026-12-20", version: 1, computedAt: "2026-12-21T00:00:00Z",
  nextCursor: null, entries: [{ rank: 1, previousRank: null, track: TRACK }] };

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [TRACK], page: 1, pageSize: 20, totalCount: 1 })));
  await page.route("**/api/v1/charts/*", (r) => r.fulfill(json(CHART)));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

/** What the header shows, left to right after the brand, each with its box and the number of lines its text takes. */
const controls = (page: Page) => page.getByRole("navigation", { name: "Site navigation" }).locator("a, button").evaluateAll((els) => els
  .filter((el) => el.checkVisibility() && el.getBoundingClientRect().width > 0)
  .map((el) => {
    const range = document.createRange();
    range.selectNodeContents(el);
    const box = el.getBoundingClientRect();
    const tops = Array.from(range.getClientRects()).filter((r) => r.width > 0).map((r) => Math.round(r.top + r.height / 2));
    return { name: el.getAttribute("aria-label") ?? el.textContent, width: box.width, height: box.height, right: box.right,
      lines: tops.length === 0 ? 1 : Math.max(...tops) - Math.min(...tops) > 8 ? 2 : 1 };
  }));

async function expectHeader(page: Page, width: number, names: string[]) {
  await expect.poll(async () => (await controls(page)).map((c) => c.name), { message: `the header at ${width}` }).toEqual(names);
  for (const c of await controls(page)) {
    expect(Math.round(c.height), `${c.name} is 44 px tall at ${width}`).toBeGreaterThanOrEqual(44);
    expect(Math.round(c.width), `${c.name} is 44 px wide at ${width}`).toBeGreaterThanOrEqual(44);
    expect(c.right, `${c.name} is on the screen at ${width}`).toBeLessThanOrEqual(width);
    expect(c.lines, `${c.name} is on one line at ${width}`).toBe(1);
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), `no sideways scroll at ${width}`)
    .toBeLessThanOrEqual(0);
}

test("signed out: a Menu below 640 px, everything in the row from 640", async ({ page }) => {
  await mocks(page);
  for (const width of [320, 360, 390, 639, 640]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/discover");
    await expect(page.getByRole("link", { name: "Long Form Piece", exact: true })).toBeVisible();
    await expectHeader(page, width, width < 640
      ? ["Search", "Discover", "Sign up", "Site menu"]
      : ["Search", "Discover", "Charts", "Sign in", "Sign up", "For creators"]);
  }
});

test("signed in: Charts shows on every phone from 320 px, and there is no Menu", async ({ page }) => {
  await mocks(page);
  await loginAs(page, LISTENER_TOKEN, "lena@example.com", LANDING.listener);
  for (const width of [320, 360, 390, 639, 640]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/discover");
    await expect(page.getByRole("button", { name: "Account menu" })).toBeVisible();
    await expectHeader(page, width, ["Search", "Discover", "Charts", "Account menu"]);
  }
});

test("enlarged text: Sign up stays beside the Menu at 125%, and goes into it at 150%", async ({ page }) => {
  await mocks(page);
  await page.addInitScript(() => document.addEventListener("DOMContentLoaded", () => {
    document.documentElement.style.fontSize = sessionStorage.getItem("text") ?? "100%";
  }));
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/discover");
  for (const [text, inRow] of [["125%", true], ["150%", false]] as const) {
    await page.evaluate((t) => sessionStorage.setItem("text", t), text);
    await page.reload();
    await expect(page.getByRole("link", { name: "Long Form Piece", exact: true })).toBeVisible();
    await expectHeader(page, 390, ["Search", "Discover", ...(inRow ? ["Sign up"] : []), "Site menu"]);
    await page.getByRole("button", { name: "Site menu" }).click();
    // Never in both places.
    await expect(page.getByRole("menuitem", { name: "Sign up" })).toHaveCount(inRow ? 0 : 1);
    await page.keyboard.press("Escape");
  }
});

test("the charts can be reached from the header at 390 px", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/discover");
  const trigger = page.getByRole("button", { name: "Site menu" });
  await expect(trigger).not.toHaveAttribute("aria-current");
  await trigger.click();
  await page.getByRole("menu").getByRole("menuitem", { name: "Top 100" }).click();
  await expect(page).toHaveURL(/\/charts\/top-100$/);
  await expect(page.getByRole("heading", { level: 1, name: "Top 100" })).toBeVisible();
  await expect(trigger, "the open section").toHaveAttribute("aria-current", "true");
  await trigger.click();
  await expect(page.getByRole("menuitem", { name: "Top 100" })).toHaveAttribute("aria-current", "page");
});

test("the Menu from the keyboard: every entry, inside the window, axe, and Escape gives the focus back", async ({ page }) => {
  await mocks(page);
  for (const width of [320, 390]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/discover");
    const trigger = page.getByRole("button", { name: "Site menu" });
    await trigger.focus();
    await page.keyboard.press("Enter");
    const menu = page.getByRole("menu");
    await expect(menu.getByRole("menuitem")).toHaveText(["Top 100", "Hype", "Staff picks", "Sign in", "For creators"]);
    await expect(menu.getByRole("menuitem", { name: "Top 100" })).toBeFocused();
    const box = (await menu.boundingBox())!;
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(width);
    for (const item of await menu.getByRole("menuitem").all()) expect((await item.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    // Scanned on the menu: while it is open the rest of the page is aria-hidden on purpose.
    const results = await new AxeBuilder({ page }).include('[role="menu"]').withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
    await page.keyboard.press("Escape");
    await expect(menu).toBeHidden();
    await expect(trigger).toBeFocused();
  }
});
