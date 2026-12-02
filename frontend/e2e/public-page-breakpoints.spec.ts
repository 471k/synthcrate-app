import { test, expect, type Page } from "@playwright/test";
import { mockApiFallback } from "./helpers";

// The public product pages (the creator page, Discover and, since D18, the release page) sit on the package's page breakpoints. These pin the bands
// that visibly change and run the overflow pass. Measured from computed styles and box positions, not pixels, so
// placeholder images can't move the answer. The pairs sit ON the boundary with zero margin on purpose; a sudden failure with
// nothing relevant in the diff is most likely a classic vertical scrollbar, not a layout regression.
// (The template also covered the studio page and the creator page's quick-book bar; both went with the studios. The
// portfolio page's side column and masonry tests went with that page when /artist/:slug became the music creator
// page, UX3, and the Discover feed's column test with the feed when /discover became the music browse page, UX4.)

const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=", "base64");
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const COVER = "https://cdn.example.com/images/releases/r1/cover/c.jpg";
const TRACK = (i: number) => ({
  id: `t-${i}`, title: `Long Form Piece Number ${i}`, slug: `long-form-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno",
  // D18: rows carry their release's cover; every other row has none, so both the image and the placeholder are measured.
  coverUrl: i % 2 === 0 ? COVER : null,
});
const CREATOR = {
  id: "artist-001", name: "Maria Silva Hoxhaj", slug: "maria-silva", bio: "Long-form ambient pieces made with AI, and the stories behind them.",
  profileImageUrl: null,
  socialLinks: [{ platform: "YouTube", handle: "mariasilvahoxhaj", isVerified: true, profileUrl: "https://www.youtube.com/@mariasilvahoxhaj" }],
  tracks: Array.from({ length: 9 }, (_, i) => TRACK(i)),
  releases: [{ id: "r1", title: "A Very Long Release Title For Narrow Screens", slug: "long-release", publishedAt: "2026-11-27T00:00:00Z", trackCount: 9, coverUrl: COVER }],
};
const RELEASE = {
  id: "r1", title: "A Very Long Release Title For Narrow Screens", slug: "long-release", creatorName: CREATOR.name, creatorSlug: CREATOR.slug,
  publishedAt: "2026-11-27T00:00:00Z", coverUrl: COVER,
  tracks: Array.from({ length: 9 }, (_, i) => ({ id: `t-${i}`, title: `Long Form Piece Number ${i}`, slug: `long-form-${i}`, durationMs: 300000, generatorName: "Suno" })),
};

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  // The fixtures' images are served locally (a 1x1 PNG): an unresolvable host made each load wait on DNS.
  await page.route("https://cdn.example.com/**", (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
  await page.route("**/api/v1/creators/maria-silva", (r) => r.fulfill(json(CREATOR)));
  await page.route("**/api/v1/releases/long-release", (r) => r.fulfill(json(RELEASE)));
  // `/discover` (UX4): the track list, genres and generators.
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: CREATOR.tracks, page: 1, pageSize: 20, totalCount: CREATOR.tracks.length })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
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

test("release page: the cover sits above the title below 800 and beside it from 800", async ({ page }) => {
  await mocks(page);
  for (const [width, direction] of [[320, "column"], [799, "column"], [800, "row"]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/release/long-release");
    const cover = page.getByRole("img", { name: `Cover of ${RELEASE.title}` });
    await expect(cover).toBeVisible();
    const header = page.locator("article > header").first();
    expect(await header.evaluate((el) => getComputedStyle(el).flexDirection), `header at ${width}`).toBe(direction);
    const box = await cover.boundingBox();
    expect(Math.round(box?.width ?? 0), `square cover at ${width}`).toBe(Math.round(box?.height ?? -1));
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

test("Discover: the filter bar wraps below 800 and nothing scrolls sideways at 320", async ({ page }) => {
  await mocks(page);
  for (const [width, stacked] of [[320, true], [799, true], [800, false]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
    const genre = await page.getByRole("combobox", { name: "Genre" }).boundingBox();
    const vocals = await page.getByRole("combobox", { name: "Vocals" }).boundingBox();
    // Below page-md each filter takes the full row (stacked); from 800 they sit side by side.
    expect((vocals?.y ?? 0) > (genre?.y ?? 0), `filters stacked at ${width}`).toBe(stacked);
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

const ROUTES = ["/artist/maria-silva", "/discover", "/release/long-release"] as const;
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

// D24 DP1: the dev server (which these specs run against) never registers the service worker: its module URLs aren't
// content-hashed, so a worker there kept serving a tab the code it cached first.
test("Discover on the dev server: no service worker is registered", async ({ page }) => {
  await mocks(page);
  await page.goto("/discover");
  await expect(page.getByRole("heading", { level: 1, name: "Discover" })).toBeVisible();
  await page.waitForLoadState("networkidle");
  const registrations = await page.evaluate(async () => (await navigator.serviceWorker.getRegistrations()).length);
  expect(registrations).toBe(0);
});
