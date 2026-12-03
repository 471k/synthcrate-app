import { test, expect, type Page } from "@playwright/test";
import { mockApiFallback } from "./helpers";

// SF7 (D29): every full document load has React Router's location key "default". Keyed by it, a hard navigation
// restored whatever page last saved under "default" in the tab, so a freshly loaded page could open scrolled down.
// Fresh loads are now keyed by path: a new page starts at the top, and going back still restores the old position.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACKS = Array.from({ length: 20 }, (_, i) => ({
  id: `t-${i}`, title: `Scroll Piece ${i}`, slug: `scroll-${i}`, creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null,
}));
const CREATOR = {
  id: "artist-001", name: "Maria Silva", slug: "maria-silva", bio: "Ambient pieces.", profileImageUrl: null, socialLinks: [],
  tracks: TRACKS, releases: [],
};

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: 20 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([])));
  await page.route("**/api/v1/creators/maria-silva", (r) => r.fulfill(json(CREATOR)));
}

test("a freshly loaded page starts at the top, and back restores the page you left", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 600 });
  await page.goto("/discover");
  await expect(page.getByRole("link", { name: "Scroll Piece 19" })).toBeAttached();
  await page.evaluate(() => window.scrollTo(0, 500));
  await expect.poll(() => page.evaluate(() => Math.round(window.scrollY))).toBe(500);

  await page.goto("/artist/maria-silva");
  await expect(page.getByRole("heading", { level: 1, name: "Maria Silva" })).toBeVisible();
  // Tall enough that a wrongly restored 500 would show (whether it does depends on when the content arrives).
  expect(await page.evaluate(() => document.documentElement.scrollHeight - window.innerHeight)).toBeGreaterThan(500);
  // Give ScrollRestoration its chance to (wrongly) restore before reading the position.
  await page.waitForTimeout(300);
  expect(await page.evaluate(() => window.scrollY)).toBe(0);

  // Before SF7 both documents shared the "default" key, so leaving this page saved 0 over /discover's 500 and back
  // opened /discover at the top: this is the assertion the old key fails (checked by reverting SF7).
  await page.goBack();
  await expect(page.getByRole("link", { name: "Scroll Piece 19" })).toBeAttached();
  await expect.poll(() => page.evaluate(() => Math.round(window.scrollY))).toBe(500);
});
