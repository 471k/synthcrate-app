import { test, expect, type Page } from "@playwright/test";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// PD162 (D63): the site is dark for everyone and no longer follows the device's colour scheme. Until D63 the whole suite
// ran twice, once per scheme; now it runs once (dark) and this file proves the other half: a visitor whose device asks for
// light gets exactly the same colours. Every element's painted colours are compared, not a sample, so one forgotten
// `prefers-color-scheme` rule or one `dark:` class that still follows the device fails here.

const json = (body: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(body) });

const TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
  coverUrl: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Synthwave", genreSlug: "synthwave",
  vocalsMode: "SyntheticVocals", partOrigins: "AHSNH",
};
const GENRES = [{ id: "g1", name: "Synthwave", slug: "synthwave" }];

async function mocks(page: Page) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await page.route("**/api/v1/charts/*", (r) => r.fulfill(json({
    chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
    computedAt: "2026-11-25T03:15:00Z", nextCursor: null, entries: [{ rank: 1, previousRank: null, track: TRACK }],
  })));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [TRACK], page: 1, pageSize: 20, totalCount: 1 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: GENRES })));
  await mockGenreOptions(page, genreOptionsOf(GENRES));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

/** What every element under `root` paints, plus two colours the browser itself picks from `color-scheme`. */
function paint(page: Page, root = "html"): Promise<string[]> {
  return page.evaluate((selector) => {
    const top = document.querySelector(selector);
    if (!top) throw new Error(`no ${selector}`);
    const lines = [top, ...top.querySelectorAll("*")].map((el) => {
      const s = getComputedStyle(el);
      return [el.tagName.toLowerCase(), s.color, s.backgroundColor, s.backgroundImage, s.borderTopColor, s.outlineColor,
        s.fill, s.stroke, s.boxShadow, s.colorScheme].join(" | ");
    });
    const probe = document.createElement("div");
    document.body.appendChild(probe);
    for (const system of ["Canvas", "Field"]) {
      probe.style.backgroundColor = system;
      lines.push(`${system} = ${getComputedStyle(probe).backgroundColor}`);
    }
    probe.remove();
    return lines;
  }, root);
}

/** Paints the same page under dark, then under light, and compares. Switching the media re-resolves every rule in place. */
async function expectSameColours(page: Page, root?: string) {
  await page.emulateMedia({ colorScheme: "dark" });
  const dark = await paint(page, root);
  await page.emulateMedia({ colorScheme: "light" });
  expect(await page.evaluate(() => matchMedia("(prefers-color-scheme: light)").matches), "the device asks for light").toBe(true);
  const light = await paint(page, root);
  expect(dark.length, "the page has rendered").toBeGreaterThan(10);
  expect(light).toEqual(dark);
  // Colours have no transition in flight that could hide a change: read again once everything has settled.
  await expect.poll(() => page.evaluate(() => document.getAnimations().filter((a) => a.playState === "running").length)).toBe(0);
  expect(await paint(page, root)).toEqual(dark);
}

for (const [name, path, ready] of [
  ["home", "/", (page: Page) => page.getByRole("link", { name: "Night Drive" }).first()],
  ["Discover", "/discover", (page: Page) => page.getByRole("link", { name: "Night Drive" })],
  ["sign-in", "/login", (page: Page) => page.getByLabel("Password", { exact: true })],
] as const) {
  test(`${name} (${path}) paints the same colours on a light device as on a dark one`, async ({ page }) => {
    await mocks(page);
    await page.emulateMedia({ colorScheme: "light" });
    await page.goto(path);
    await expect(ready(page)).toBeVisible();
    await page.waitForLoadState("networkidle");
    // The canvas, on <html>'s child too: no white behind a short page or before React mounts.
    expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe("rgb(19, 19, 20)");
    await expectSameColours(page);
  });
}

test("a dialog, portalled to <body>, paints the same colours on a light device as on a dark one", async ({ page }) => {
  await mocks(page);
  await page.emulateMedia({ colorScheme: "light" });
  await page.setViewportSize({ width: 390, height: 800 });
  await page.goto("/discover");
  await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();
  await page.getByRole("button", { name: /^Filters/ }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toBeVisible();
  await expect.poll(() => dialog.evaluate((el) => el.getAnimations().length)).toBe(0);
  await expectSameColours(page, '[role="dialog"]');
});

test("before React mounts, the page is already the dark canvas on a light device", async ({ page }) => {
  await page.emulateMedia({ colorScheme: "light" });
  // The app's own script never arrives, so what shows is index.html alone.
  await page.route(/\/src\/main\.tsx/, (r) => r.abort());
  await page.goto("/");
  expect(await page.locator("#root").evaluate((el) => el.childElementCount)).toBe(0);
  expect(await page.locator('meta[name="color-scheme"]').getAttribute("content")).toBe("dark");
  expect(await page.locator('meta[name="theme-color"]').getAttribute("content")).toBe("#131314");
  // The meta tag alone makes the browser's own canvas dark, before any stylesheet.
  const canvas = await page.evaluate(() => {
    const probe = document.createElement("div");
    probe.style.backgroundColor = "Canvas";
    document.body.appendChild(probe);
    const colour = getComputedStyle(probe).backgroundColor;
    probe.remove();
    return colour;
  });
  expect(canvas).not.toBe("rgb(255, 255, 255)");
});
