import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { mockApiFallback } from "./helpers";

// D69 (PD196, PP3): the search page shows the same track rows on "All" and on "Tracks", its release covers are square, and
// the five lines under a creator are never wider than 20rem.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const NOW = "2026-12-24T09:00:00Z";
const COVER = "https://cdn.test/covers/tall.svg";
const TRACKS = Array.from({ length: 5 }, (_, i) => ({
  id: `t-${i}`, title: `Nebula Piece Number ${i}`, slug: `nebula-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno",
  coverUrl: null, durationMs: 200000, publishedAt: NOW, genreName: "Ambient", genreSlug: "ambient", vocalsMode: "SyntheticVocals",
  aiClassification: "FullyAi", partOrigins: "AHSNH", hasPreview: true,
}));
const RELEASES = Array.from({ length: 5 }, (_, i) => ({
  id: `r-${i}`, title: `Nebula Sessions ${i + 1}`, slug: `nebula-sessions-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  // The first has a picture, the others a drawn cover.
  coverUrl: i === 0 ? COVER : null, publishedAt: NOW,
}));
const group = <T,>(items: T[]) => ({ items, count: items.length, countCapped: false, hasMore: false });

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route(COVER, (r) => r.fulfill({ status: 200, contentType: "image/svg+xml",
    body: '<svg xmlns="http://www.w3.org/2000/svg" width="640" height="640"><rect width="640" height="640" fill="teal"/></svg>' }));
  await page.route("**/api/v1/search?*", (r) => {
    const type = new URL(r.request().url()).searchParams.get("type") ?? "all";
    return r.fulfill(json({ type, page: 1, tracks: type === "releases" ? null : group(TRACKS), releases: type === "tracks" ? null : group(RELEASES),
      creators: type === "all" ? group([]) : null }));
  });
}

const visibleStrip = (page: Page) => page.getByRole("list", { name: "Tracks" }).getByRole("listitem").first()
  .getByTestId("provenance-lines").filter({ visible: true });

test("the five lines are 96 px wide on both tabs at 1280, and at most 320 px at 900", async ({ page }) => {
  await mocks(page);
  for (const path of ["/search?q=nebula", "/search?q=nebula&type=tracks"]) {
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto(path);
    await expect(visibleStrip(page)).toHaveCount(1);
    expect(Math.round((await visibleStrip(page).boundingBox())!.width), `${path} at 1280`).toBe(96);
    await page.setViewportSize({ width: 900, height: 900 });
    await expect(visibleStrip(page)).toHaveCount(1);
    expect(Math.round((await visibleStrip(page).boundingBox())!.width), `${path} at 900`).toBeLessThanOrEqual(320);
  }
});

test("release covers are square and as wide as their column, with a picture and without", async ({ page }) => {
  await mocks(page);
  for (const width of [390, 800, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/search?q=nebula");
    const items = page.getByRole("region", { name: /^Releases/ }).getByRole("listitem");
    await expect(items).toHaveCount(5);
    for (const i of [0, 1]) {
      const cover = await items.nth(i).getByRole("link").first().evaluate((link) => {
        const box = link.firstElementChild!.getBoundingClientRect();
        return { width: box.width, height: box.height, column: link.getBoundingClientRect().width };
      });
      expect(Math.abs(cover.width - cover.height), `cover ${i} is square at ${width}`).toBeLessThanOrEqual(1);
      expect(Math.abs(cover.width - cover.column), `cover ${i} fills its column at ${width}`).toBeLessThanOrEqual(1);
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
  }
});

test("the first screen of All passes axe at 1280 and 390", async ({ page }) => {
  await mocks(page);
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/search?q=nebula");
    await expect(visibleStrip(page)).toHaveCount(1);
    const results = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
  }
});
