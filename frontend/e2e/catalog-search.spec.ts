import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// D53 (PD85, DS6): catalog search. The header's box from page-lg (1100), a 44 px magnifying-glass link below it; the
// `/search` page with its tabs, groups and pager; noindex,follow; axe-clean; nothing scrolls sideways.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACK = (i: number) => ({
  id: `t-${i}`, title: `Nebula Piece Number ${i}`, slug: `nebula-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  generatorName: "Suno", coverUrl: null, durationMs: 200000, publishedAt: "2026-12-01T00:00:00Z", genreName: "Ambient", genreSlug: "ambient",
  vocalsMode: null,
});
const group = <T,>(items: T[], count = items.length, countCapped = false, hasMore = false) => ({ items, count, countCapped, hasMore });
const RELEASES = Array.from({ length: 5 }, (_, i) => ({
  id: `r-${i}`, title: `Nebula Sessions Volume ${i + 1} With A Long Title`, slug: `nebula-sessions-${i}`, creatorName: "Maria Silva Hoxhaj",
  creatorSlug: "maria-silva", coverUrl: null, publishedAt: "2026-12-01T00:00:00Z",
}));
const CREATORS = [{ id: "c-1", name: "Nebula Kid", slug: "nebula-kid", imageUrl: null }];

let lastQuery = "";
async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/search?*", (r) => {
    const url = new URL(r.request().url());
    lastQuery = url.search;
    const type = url.searchParams.get("type") ?? "all";
    if (type === "tracks") {
      return r.fulfill(json({ type, page: Number(url.searchParams.get("page") ?? "1"),
        tracks: group(Array.from({ length: 20 }, (_, i) => TRACK(i)), 50, true, true), releases: null, creators: null }));
    }
    return r.fulfill(json({ type: "all", page: 1, tracks: group(Array.from({ length: 5 }, (_, i) => TRACK(i)), 50, true, true),
      releases: group(RELEASES, 7, false, true), creators: group(CREATORS) }));
  });
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [TRACK(0)], page: 1, pageSize: 20, totalCount: 1 })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

/** The header's magnifying glass. The footer has a "Search" link too, at every width (D64). */
const headerSearchLink = (page: Page) => page.getByRole("banner").getByRole("link", { name: "Search", exact: true });
const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
async function expectNoAxe(page: Page, label: string) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, `${label}\n` + results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

test("from 1100 the header has a search box; Enter opens the results, which pass axe", async ({ page }) => {
  await mocks(page);
  for (const width of [1100, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    const box = page.getByRole("search", { name: "Site search" }).getByRole("searchbox");
    await expect(box).toBeVisible();
    expect(Math.round((await box.boundingBox())!.height), `a 44 px box at ${width}`).toBeGreaterThanOrEqual(44);
    await expect(headerSearchLink(page)).toBeHidden();
    // The header keeps its height and doesn't fold.
    expect(Math.round((await page.locator("header[aria-label='Site header']").boundingBox())!.height)).toBe(57);
    await expect(page.getByRole("button", { name: "Site menu" })).toHaveCount(0);
    await box.fill("nebula");
    await box.press("Enter");
    await expect(page).toHaveURL(/\/search\?q=nebula$/);
    await expect.poll(() => lastQuery).toBe("?q=nebula");
    await expect(page.getByRole("heading", { name: "Tracks 50+ tracks" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Releases 7 releases" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Creators 1 creator" })).toBeVisible();
    await expect(page.locator('meta[name="robots"]')).toHaveAttribute("content", "noindex,follow");
    await expect(box).toHaveValue("nebula");
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
    await expectNoAxe(page, `/search at ${width}`);
  }
});

test("below 1100 a 44 px search link replaces the box, at 100 % and 200 % text, without sideways scroll", async ({ page }) => {
  await mocks(page);
  for (const width of [320, 390, 800, 1099]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    const link = headerSearchLink(page);
    await expect(link, `the link at ${width}`).toBeVisible();
    const b = (await link.boundingBox())!;
    expect(Math.round(b.height), `44 px tall at ${width}`).toBeGreaterThanOrEqual(44);
    expect(Math.round(b.width), `44 px wide at ${width}`).toBeGreaterThanOrEqual(44);
    await expect(page.getByRole("search", { name: "Site search" })).toBeHidden();
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
  await page.addInitScript(() => document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = "200%"; }));
  await page.setViewportSize({ width: 390, height: 900 });
  await page.goto("/discover");
  await expect(headerSearchLink(page)).toBeVisible();
  const row = await page.getByTestId("public-header-row").evaluate((el) => el.scrollWidth - el.clientWidth);
  expect(row, "the header row fits at 390 with 200 % text").toBeLessThanOrEqual(0);
});

test("at 390 the search page: tabs, a type's page with Next, and axe", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 390, height: 800 });
  await page.goto("/discover");
  await headerSearchLink(page).click();
  await expect(page).toHaveURL(/\/search$/);
  await expect(page.getByText("Search the catalog")).toBeVisible();
  await expectNoAxe(page, "/search empty at 390");
  const box = page.getByRole("main").getByRole("searchbox");
  await box.fill("nebula");
  await box.press("Enter");
  await expect(page.getByRole("heading", { name: "Tracks 50+ tracks" })).toBeVisible();
  const tabs = page.getByRole("navigation", { name: "Result types" });
  for (const name of ["All", "Tracks", "Releases", "Creators"]) {
    expect(Math.round((await tabs.getByRole("link", { name }).boundingBox())!.height), `${name} tab`).toBeGreaterThanOrEqual(44);
  }
  await tabs.getByRole("link", { name: "Tracks" }).click();
  await expect(page).toHaveURL(/\/search\?q=nebula&type=tracks$/);
  await expect(page.getByRole("link", { name: "Nebula Piece Number 19" })).toBeVisible();
  await page.getByRole("navigation", { name: "Pagination" }).getByRole("link", { name: "Next" }).click();
  await expect(page).toHaveURL(/\/search\?q=nebula&type=tracks&page=2$/);
  await expect.poll(() => lastQuery).toBe("?q=nebula&type=tracks&page=2");
  expect(await overflow(page)).toBeLessThanOrEqual(0);
  await expectNoAxe(page, "/search tracks page 2 at 390");
});
