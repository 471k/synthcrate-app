import { test, expect, type Page } from "@playwright/test";
import { mockApiFallback } from "./helpers";

// SF7 (D29): every full document load has React Router's location key "default". Keyed by it, a hard navigation
// restored whatever page last saved under "default" in the tab, so a freshly loaded page could open scrolled down.
// Fresh loads are now keyed by path: a new page starts at the top, and going back still restores the old position.
//
// D67: the router restores once, while a list is still its loading rows and the page is too short, so Back stopped
// near the top. The dev server hid it: its modules load so slowly that the mocked tracks came first. These tests make
// the answer late on purpose, and they also run on the built site (playwright.built.config.ts).

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const tracks = (count: number) => Array.from({ length: count }, (_, i) => ({
  id: `t-${i}`, title: `Scroll Piece ${i}`, slug: `scroll-${i}`, creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null,
}));
const TRACKS = tracks(20);
const CREATOR = {
  id: "artist-001", name: "Maria Silva", slug: "maria-silva", bio: "Ambient pieces.", profileImageUrl: null, socialLinks: [],
  tracks: TRACKS, releases: [],
};
const CHART = {
  chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
  computedAt: "2026-11-25T03:15:00Z", nextCursor: null, entries: tracks(60).map((track, i) => ({ rank: i + 1, previousRank: null, track })),
};
const SAVED = 500;
// A chart's loading state is tall enough for 500 by itself; further down a long chart it isn't.
const SAVED_ON_A_CHART = 1500;

/** The mocked site. Set `answer.delayMs` before a navigation to make that page's list late. */
async function mocks(page: Page) {
  const answer = { delayMs: 0 };
  const late = (body: unknown) => async (route: Parameters<Parameters<Page["route"]>[1]>[0]) => {
    if (answer.delayMs > 0) await new Promise((resolve) => setTimeout(resolve, answer.delayMs));
    await route.fulfill(json(body));
  };
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", late({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: 20 }));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([])));
  await page.route("**/api/v1/charts/top-100*", late(CHART));
  await page.route("**/api/v1/creators/maria-silva", late(CREATOR));
  await page.setViewportSize({ width: 1280, height: 600 });
  return answer;
}

const scrollY = (page: Page) => page.evaluate(() => Math.round(window.scrollY));
const lastTrack = (page: Page) => page.getByRole("link", { name: "Scroll Piece 19" });

/** Opens a list and leaves the page at `saved`. */
async function openAndScroll(page: Page, path: string, saved = SAVED) {
  await page.goto(path);
  await expect(lastTrack(page)).toBeAttached();
  await page.evaluate((y) => window.scrollTo(0, y), saved);
  await expect.poll(() => scrollY(page)).toBe(saved);
}

/** The list is there and the page is at `saved`: now, and still a moment later. */
async function expectRestored(page: Page, saved = SAVED) {
  await expect(lastTrack(page)).toBeAttached();
  await expect.poll(() => scrollY(page)).toBe(saved);
  // A fixed wait on purpose: "it stays there" has no event to wait for. Long enough for a late second scroll to show.
  await page.waitForTimeout(300);
  expect(await scrollY(page)).toBe(saved);
}

test("a freshly loaded page starts at the top, and back restores the page you left", async ({ page }) => {
  await mocks(page);
  await openAndScroll(page, "/discover");

  await page.goto("/artist/maria-silva");
  await expect(page.getByRole("heading", { level: 1, name: "Maria Silva" })).toBeVisible();
  // Tall enough that a wrongly restored 500 would show (whether it does depends on when the content arrives).
  expect(await page.evaluate(() => document.documentElement.scrollHeight - window.innerHeight)).toBeGreaterThan(SAVED);
  // Give ScrollRestoration its chance to (wrongly) restore before reading the position.
  await page.waitForTimeout(300);
  expect(await scrollY(page)).toBe(0);

  // Before SF7 both documents shared the "default" key, so leaving this page saved 0 over /discover's 500 and back
  // opened /discover at the top: this is the assertion the old key fails (checked by reverting SF7).
  await page.goBack();
  await expectRestored(page);
});

for (const [name, path, next, saved] of [
  ["Discover", "/discover", "/artist/maria-silva", SAVED],
  ["a chart", "/charts/top-100", "/artist/maria-silva", SAVED_ON_A_CHART],
  ["a creator page", "/artist/maria-silva", "/discover", SAVED],
] as const) {
  test(`back to ${name} waits for a late list, then goes to the place you left`, async ({ page }) => {
    const answer = await mocks(page);
    await openAndScroll(page, path, saved);
    await page.goto(next);
    await expect(lastTrack(page)).toBeAttached();

    answer.delayMs = 400;
    await page.goBack();
    await expectRestored(page, saved);
  });
}

test("back inside the app works after the list has left the cache", async ({ page }) => {
  await page.clock.install();
  await mocks(page);
  await openAndScroll(page, "/discover");
  // A click made by the page's own script: a real one would first scroll the link into view and move the saved place.
  await page.getByRole("link", { name: "Maria Silva" }).first().evaluate((link: HTMLElement) => link.click());
  await expect(page.getByRole("heading", { level: 1, name: "Maria Silva" })).toBeVisible();
  // RTK Query drops an unused list after 60 s, so Back shows the loading rows first, as after a minute's reading.
  await page.clock.fastForward(61_000);

  const again = page.waitForRequest("**/api/v1/tracks?*");
  await page.goBack();
  await again;
  await expectRestored(page);
});

test("a visitor who scrolls while the list loads stays where they went", async ({ page }) => {
  const answer = await mocks(page);
  await openAndScroll(page, "/discover");
  await page.goto("/artist/maria-silva");
  await expect(lastTrack(page)).toBeAttached();

  answer.delayMs = 1500;
  await page.goBack();
  // The loading rows are up and the router has stopped at the end of the short page.
  await expect.poll(() => scrollY(page)).toBeGreaterThan(100);
  await page.mouse.move(640, 300);
  await page.mouse.wheel(0, -1000);
  await expect.poll(() => scrollY(page)).toBe(0);
  await expect(lastTrack(page)).not.toBeAttached();

  await expect(lastTrack(page)).toBeAttached();
  // A fixed wait on purpose: nothing should happen, and that has no event to wait for.
  await page.waitForTimeout(500);
  expect(await scrollY(page)).toBe(0);
});
