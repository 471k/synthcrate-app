import { test, expect, type Page } from "@playwright/test";
import { mockApiFallback } from "./helpers";

// The public product pages (the creator page, Discover, the portfolio feed) sit on the package's page breakpoints.
// These pin the bands that visibly change and run the overflow pass. Measured from computed styles (grid tracks, column count), not positions, so placeholder
// images can't move the answer. The pairs sit ON the boundary with zero margin on purpose; a sudden failure with
// nothing relevant in the diff is most likely a classic vertical scrollbar, not a layout regression.
// (The template also covered the studio page and the creator page's quick-book bar; both went with the studios. The
// portfolio page's side column and masonry tests went with that page when /artist/:slug became the music creator
// page, UX3, 2026-11-28.)

const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=", "base64");
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const IMG = (i: number) => ({ imageId: `img-${i}`, imageUrl: `https://cdn.example.com/p${i}.jpg`, style: i % 2 ? "blackwork" : "fine-line", category: null });
const TRACK = (i: number) => ({
  id: `t-${i}`, title: `Long Form Piece Number ${i}`, slug: `long-form-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno",
});
const CREATOR = {
  id: "artist-001", name: "Maria Silva Hoxhaj", slug: "maria-silva", bio: "Long-form ambient pieces made with AI, and the stories behind them.",
  profileImageUrl: null,
  socialLinks: [{ platform: "YouTube", handle: "mariasilvahoxhaj", isVerified: true, profileUrl: "https://www.youtube.com/@mariasilvahoxhaj" }],
  tracks: Array.from({ length: 9 }, (_, i) => TRACK(i)),
  releases: [{ id: "r1", title: "A Very Long Release Title For Narrow Screens", slug: "long-release", publishedAt: "2026-11-27T00:00:00Z", trackCount: 9 }],
};
const FEED = Array.from({ length: 9 }, (_, i) => ({
  ...IMG(i), artistName: "Maria Silva Hoxhaj", artistSlug: "maria-silva",
  averageRating: 4.5, reviewCount: 8, imageAverageRating: null, imageReviewCount: 0, viewCount: 40,
}));

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  // The fixtures' images are served locally (a 1x1 PNG): an unresolvable host made each load wait on DNS.
  await page.route("https://cdn.example.com/**", (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
  await page.route("**/api/v1/creators/maria-silva", (r) => r.fulfill(json(CREATOR)));
  await page.route("**/api/v1/public/portfolio/feed*", (r) => r.fulfill(json(FEED)));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

test("creator page: the photo sits above the name below 800 and beside it from 800", async ({ page }) => {
  await mocks(page);
  for (const [width, direction] of [[799, "column"], [800, "row"]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/artist/maria-silva");
    const heading = page.getByRole("heading", { level: 1, name: CREATOR.name });
    await expect(heading).toBeVisible();
    const header = page.locator("article > header").first();
    expect(await header.evaluate((el) => getComputedStyle(el).flexDirection), `header at ${width}`).toBe(direction);
    expect(await overflow(page)).toBeLessThanOrEqual(0);
  }
});

test("Discover: the feed is one column below 800, two from 800, three from 1100", async ({ page }) => {
  await mocks(page);
  for (const [width, cols] of [[799, "1"], [800, "2"], [1099, "2"], [1100, "3"]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await expect(page.getByLabel(/Maria Silva Hoxhaj/).first()).toBeVisible();
    const masonry = page.locator('[class*="page-lg:columns-3"]').first();
    expect(await masonry.evaluate((el) => getComputedStyle(el).columnCount), `columns at ${width}`).toBe(cols);
  }
});

const ROUTES = ["/artist/maria-silva", "/discover"] as const;
const WIDTHS = [320, 390, 420, 768, 799, 800, 1024, 1099, 1100, 1440] as const;

// Each route loads once and is then resized through the ten widths (media queries re-evaluate on resize, as in
// the other breakpoint tests). Repeated full loads made the Windows dev server stall, leaving a white page.
test("public product pages: no sideways scroll at ten widths", async ({ page }) => {
  test.setTimeout(180_000);
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await mocks(page);
  for (const route of ROUTES) {
    await page.setViewportSize({ width: WIDTHS[0], height: 900 });
    await page.goto(route);
    await expect(page.getByRole("heading").first(), `${route} rendered nothing; page errors: ${errors.join(" | ")}`).toBeVisible({ timeout: 15_000 });
    await page.waitForLoadState("networkidle");
    for (const width of WIDTHS) {
      await page.setViewportSize({ width, height: 900 });
      await page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
      expect(await overflow(page), `${route} at ${width}`).toBeLessThanOrEqual(0);
    }
  }
  expect(errors, "page errors").toEqual([]);
});
