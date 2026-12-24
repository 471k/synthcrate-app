import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { mockApiFallback } from "./helpers";

// D64 (PD158, PD159, PD163): the home page's first screen, its charts on plates and its crates. Measured in the browser:
// what moves and when, how much the page shifts while its five reads arrive, and the room each row keeps for its title.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const NOW = "2026-12-24T10:00:00Z";
const AUDIO_HOST = "https://acct.r2.cloudflarestorage.com";
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const track = (id: string, title: string, extra: Record<string, unknown> = {}) => ({
  id, title, slug: id, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null,
  durationMs: 200000, publishedAt: NOW, genreName: "Ambient", genreSlug: "ambient", vocalsMode: "SyntheticVocals",
  aiClassification: "FullyAi", partOrigins: "AHSNH", hasPreview: true, ...extra,
});
const TOP = Array.from({ length: 10 }, (_, i) => track(`top-${i + 1}`, i === 0 ? "Midnight Ferry" : `A Long Form Piece Number ${i + 1}`));
const HYPE = Array.from({ length: 10 }, (_, i) => track(`hype-${i + 1}`, `A Rising Piece Number ${i + 1}`));
const PICKS = Array.from({ length: 10 }, (_, i) => track(`pick-${i + 1}`, `Chosen Piece Number ${i + 1}`));
const LATEST = Array.from({ length: 12 }, (_, i) => track(`new-${i + 1}`, `Fresh Piece Number ${i + 1}`));
const chart = (chartType: string, tracks: unknown[]) => ({
  chartType, genreSlug: null, periodStart: "2026-12-21", periodEnd: "2026-12-27", version: 1, computedAt: NOW, nextCursor: null,
  entries: tracks.map((t, i) => ({ rank: i + 1, previousRank: null, track: t })),
});

/** A mono 16-bit WAV with a quiet tone (Playwright's Chromium may lack AAC). */
function wav(seconds: number): Buffer {
  const rate = 8000;
  const n = rate * seconds;
  const b = Buffer.alloc(44 + n * 2);
  b.write("RIFF", 0); b.writeUInt32LE(36 + n * 2, 4); b.write("WAVE", 8); b.write("fmt ", 12);
  b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(rate, 24);
  b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write("data", 36); b.writeUInt32LE(n * 2, 40);
  for (let i = 0; i < n; i++) b.writeInt16LE(Math.round(Math.sin((2 * Math.PI * 440 * i) / rate) * 2000), 44 + i * 2);
  return b;
}
const CLIP = wav(30);

interface Delays { top?: number; picks?: number; latest?: number; hype?: number; genres?: number }

async function mocks(page: Page, { delays = {}, top = TOP }: { delays?: Delays; top?: unknown[] } = {}) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  const answer = async (pattern: string, body: unknown, ms = 0) => {
    await page.route(pattern, async (r) => {
      if (ms > 0) await new Promise((resolve) => setTimeout(resolve, ms));
      await r.fulfill(json(body)).catch(() => undefined); // the page may have closed meanwhile
    });
  };
  await answer("**/api/v1/charts/top-100*", chart("OverallTop100", top), delays.top);
  await answer("**/api/v1/charts/hype*", chart("Hype", HYPE), delays.hype);
  await answer("**/api/v1/charts/staff-picks*", chart("StaffPicks", PICKS), delays.picks);
  await answer("**/api/v1/tracks?*", { tracks: LATEST, page: 1, pageSize: 12, totalCount: 12 }, delays.latest);
  await answer("**/api/v1/genres", { genres: [{ id: "g1", name: "Ambient", slug: "ambient" }, { id: "g2", name: "House", slug: "house" }] }, delays.genres);
  await page.route("**/api/v1/tracks/*/preview", (r) => r.fulfill(json({
    url: `${AUDIO_HOST}/clip.m4a?X-Amz-Signature=test`, expiresAt: new Date(Date.now() + 300_000).toISOString(),
    startMs: 40000, durationMs: 30000, trackDurationMs: 200000, minListenMs: 30000,
  })));
  await page.route(`${AUDIO_HOST}/**`, (r) => r.fulfill({ status: 200, contentType: "audio/wav", body: CLIP }));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
/** Right after a resize the browser can still hold the old width's styles for one frame (measured: the header at 400). */
const twoFrames = (page: Page) => page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
const hero = (page: Page) => page.getByRole("region", { name: "Midnight Ferry" });
/** The three rings of light: their animation's name and state, as the browser computes them. */
const rings = (page: Page) => page.locator(".flare").evaluateAll((els) => els.map((el) => {
  const s = getComputedStyle(el);
  return `${s.animationName} ${s.animationPlayState}`;
}));
/** Every running animation on the page. Spinners aside, there must be none unless a track plays. */
const running = (page: Page) => page.evaluate(() => document.getAnimations()
  .filter((a) => a.playState === "running" && (a.effect?.getTiming().iterations ?? 1) === Infinity).length);

test.describe("the first screen", () => {
  test("shows the No. 1, beside its record, and fits the window at 1280", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto("/");
    await expect(page.getByRole("heading", { level: 1, name: "New music made with AI, charted every week." })).toBeVisible();
    await expect(hero(page).getByText("No. 1 this week")).toBeVisible();
    const title = (await hero(page).getByRole("heading", { level: 2 }).boundingBox())!;
    const record = (await page.getByTestId("record-art").boundingBox())!;
    const play = (await hero(page).getByRole("button", { name: "Play Midnight Ferry by Maria Silva Hoxhaj" }).boundingBox())!;
    expect(record.x, "the record is right of the text").toBeGreaterThanOrEqual(title.x + title.width);
    expect(play.y + play.height, "the play button is above the fold").toBeLessThanOrEqual(900);
    expect([play.width, play.height]).toEqual([92, 92]);
    expect(await overflow(page)).toBeLessThanOrEqual(0);
  });

  test("below 800 the record comes first, then the text", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/");
    await expect(hero(page)).toBeVisible();
    const record = (await page.getByTestId("record-art").boundingBox())!;
    const h1 = (await page.getByRole("heading", { level: 1 }).boundingBox())!;
    expect(record.y + record.height).toBeLessThanOrEqual(h1.y);
  });

  test("the rings stand still, turn while the track plays, and stop where they are on pause", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto("/");
    await expect(hero(page)).toBeVisible();
    await page.waitForLoadState("networkidle");
    expect(await rings(page)).toEqual(Array(3).fill("flare-turn paused"));
    expect(await running(page), "nothing moves while nothing plays").toBe(0);

    await hero(page).getByRole("button", { name: /^Play Midnight Ferry/ }).click();
    await expect.poll(() => rings(page)).toEqual(Array(3).fill("flare-turn running"));
    const angle = () => page.getByTestId("record-flare-rim").evaluate((el) => getComputedStyle(el).transform);
    const early = await angle();
    await expect.poll(angle).not.toBe(early);

    await hero(page).getByRole("button", { name: "Pause Midnight Ferry" }).click();
    await expect.poll(() => rings(page)).toEqual(Array(3).fill("flare-turn paused"));
    const stopped = await angle();
    expect(stopped, "it stops where it is, not at the start").not.toBe("none");
    await page.waitForTimeout(300);
    expect(await angle()).toBe(stopped);

    // Another track in the player doesn't move this record.
    await page.getByRole("list", { name: "Top 10 this week" }).getByRole("button", { name: /^Play A Long Form Piece Number 2 / }).click();
    await expect(page.getByRole("region", { name: "Player" }).getByRole("link", { name: "A Long Form Piece Number 2" })).toBeVisible();
    await expect.poll(() => page.locator("audio").first().evaluate((a: HTMLAudioElement) => a.paused)).toBe(false);
    expect(await rings(page)).toEqual(Array(3).fill("flare-turn paused"));
  });

  test("below page-md the rings never turn, not even for the playing track", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 799, height: 844 });
    await page.goto("/");
    await page.getByRole("button", { name: /^Play Midnight Ferry/ }).first().click();
    await expect(page.getByTestId("record-flare-rim")).toHaveAttribute("data-playing", "true");
    for (const ring of await rings(page)) expect(ring).toMatch(/^none /);
    expect(await running(page)).toBe(0);
  });

  test("under reduced motion there is no animation at all, playing or not", async ({ page }) => {
    await page.emulateMedia({ reducedMotion: "reduce" });
    await mocks(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto("/");
    await hero(page).getByRole("button", { name: /^Play Midnight Ferry/ }).click();
    await expect.poll(() => page.locator("audio").first().evaluate((a: HTMLAudioElement) => a.paused)).toBe(false);
    await expect(hero(page).getByRole("button", { name: "Pause Midnight Ferry" })).toBeVisible();
    for (const ring of await rings(page)) expect(ring).toMatch(/^none /);
    expect(await running(page)).toBe(0);
  });

  test("a No. 1 that is gone gives way to a staff pick, never to rank 2", async ({ page }) => {
    await mocks(page);
    await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({
      ...chart("OverallTop100", []), entries: TOP.slice(1).map((t, i) => ({ rank: i + 2, previousRank: null, track: t })) })));
    await page.goto("/");
    const pick = page.getByRole("region", { name: "Chosen Piece Number 1", exact: true });
    await expect(pick.getByText("Staff pick")).toBeVisible();
  });
});

// The three reads that decide the first screen, in every order, 300 to 1200 ms late; the other two in between.
const ORDERS = [["top", "picks", "latest"], ["top", "latest", "picks"], ["picks", "top", "latest"],
  ["picks", "latest", "top"], ["latest", "top", "picks"], ["latest", "picks", "top"]] as const;
for (const [width, height] of [[1280, 900], [390, 844]] as const) {
  test(`the page hardly shifts at ${width} while its lists arrive, whatever the order`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width, height });
    await page.addInitScript(() => {
      const w = window as unknown as { shift: number };
      w.shift = 0;
      new PerformanceObserver((list) => {
        for (const e of list.getEntries() as unknown as { value: number; hadRecentInput: boolean }[]) if (!e.hadRecentInput) w.shift += e.value;
      }).observe({ type: "layout-shift", buffered: true });
    });
    for (const order of ORDERS) {
      await page.unrouteAll({ behavior: "ignoreErrors" });
      const delays: Delays = { hype: 500, genres: 900 };
      order.forEach((name, i) => { delays[name] = 300 + i * 450; });
      await mocks(page, { delays });
      await page.goto("/");
      // This measures how far things move, not how fast they come: a busy machine gets time to load.
      await expect(hero(page)).toBeVisible({ timeout: 15_000 });
      await expect(page.getByRole("list", { name: "New tracks" })).toBeVisible();
      await expect(page.getByRole("list", { name: "Staff picks" })).toBeVisible();
      await page.waitForTimeout(200);
      const shift = await page.evaluate(() => (window as unknown as { shift: number }).shift);
      expect(shift, `shift when the answers come as ${order.join(", ")}`).toBeLessThanOrEqual(0.1);
    }
  });
}

test.describe("rows on the plates", () => {
  test("keep room for the title at every width; the lines' button from 800, the menu's words below", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 320, height: 900 });
    await page.goto("/");
    const list = page.getByRole("list", { name: "Top 10 this week" });
    const row = list.locator(":scope > li").nth(9);
    await expect(row).toBeAttached();
    for (const [width, room] of [[320, 64], [390, 64], [800, 120], [1100, 120], [1280, 120]] as const) {
      await page.setViewportSize({ width, height: 900 });
      const link = row.getByRole("link", { name: "A Long Form Piece Number 10" });
      const column = await link.evaluate((el) => el.closest(".\\@container")!.getBoundingClientRect().width);
      const tag = row.getByTestId("row-ai-tag");
      const taken = (await tag.isVisible()) ? (await tag.boundingBox())!.width + 8 : 0;
      expect(column - taken, `room for the title at ${width}`).toBeGreaterThanOrEqual(room);
      const lines = row.getByRole("button", { name: "How A Long Form Piece Number 10 was made" });
      if (width >= 800) {
        await expect(lines, `the lines at ${width}`).toBeVisible();
        const box = (await lines.boundingBox())!;
        expect([Math.round(box.width), Math.round(box.height)]).toEqual([132, 46]);
      } else {
        await expect(lines, `no room for the lines at ${width}`).toBeHidden();
      }
      const play = (await row.getByRole("button", { name: /^Play / }).boundingBox())!;
      expect([Math.round(play.width), Math.round(play.height)]).toEqual([44, 44]);
      expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
    }
  });

  test("from 1100 the ten rows are in two columns, filled downwards", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1100, height: 900 });
    await page.goto("/");
    const rows = page.getByRole("list", { name: "Top 10 this week" }).locator(":scope > li");
    await expect(rows).toHaveCount(10);
    const at = await rows.evaluateAll((els) => els.map((el) => ({ x: Math.round(el.getBoundingClientRect().x), y: Math.round(el.getBoundingClientRect().y) })));
    expect(new Set(at.slice(0, 5).map((p) => p.x)).size).toBe(1);
    expect(at[5].x).toBeGreaterThan(at[0].x);
    expect(at.slice(5).map((p) => p.y)).toEqual(at.slice(0, 5).map((p) => p.y));
  });

  test("the lines' button opens the track's five parts, inside the window, in both columns", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1100, height: 900 });
    await page.goto("/");
    const rows = page.getByRole("list", { name: "Top 10 this week" }).locator(":scope > li");
    for (const i of [1, 6]) {
      await rows.nth(i).getByRole("button", { name: /^How .* was made$/ }).click();
      const panel = page.getByRole("group", { name: "How this track was made" });
      await expect(panel).toContainText("Made with Suno");
      const box = (await panel.boundingBox())!;
      expect(box.x).toBeGreaterThanOrEqual(0);
      expect(box.x + box.width).toBeLessThanOrEqual(1100);
      await page.keyboard.press("Escape");
      await expect(panel).toHaveCount(0);
    }
  });

  test("at 390 the row's menu starts with how the track was made", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/");
    await page.getByRole("list", { name: "Top 10 this week" }).getByRole("button", { name: "More actions for Midnight Ferry" }).click();
    const lines = page.getByRole("menu").locator("span.block").filter({ visible: true });
    await expect(lines.nth(0)).toHaveText("Fully AI");
    await expect(lines.nth(1)).toHaveText("Made with Suno");
  });
});

test.describe("crates", () => {
  test("the whole crate is reachable with Tab, and the item with the focus is in view", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto("/");
    const crate = page.getByRole("list", { name: "New tracks" });
    await expect(crate.getByRole("link", { name: "Fresh Piece Number 1", exact: true })).toBeVisible();
    const scrolls = () => crate.evaluate((el) => ({ left: el.scrollLeft, hidden: el.scrollWidth - el.clientWidth }));
    expect((await scrolls()).hidden, "the crate holds more than it shows").toBeGreaterThan(0);
    await crate.getByRole("link", { name: "Fresh Piece Number 1", exact: true }).focus();
    const last = crate.getByRole("link", { name: "Fresh Piece Number 12", exact: true });
    for (let i = 0; i < 60 && !(await last.evaluate((el) => el === document.activeElement)); i++) await page.keyboard.press("Tab");
    await expect(last).toBeFocused();
    const item = (await last.locator("xpath=ancestor::li").boundingBox())!;
    const box = (await crate.boundingBox())!;
    expect(item.x).toBeGreaterThanOrEqual(box.x);
    expect(item.x + item.width).toBeLessThanOrEqual(box.x + box.width + 1);
    expect((await scrolls()).left).toBeGreaterThan(0);
    expect(await overflow(page), "the crate scrolls, the page doesn't").toBeLessThanOrEqual(0);
  });

  test("a click on a cover opens the track; the creator and the play button are their own targets", async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto("/");
    const item = page.getByRole("list", { name: "Staff picks" }).locator(":scope > li").first();
    await item.scrollIntoViewIfNeeded();
    await item.hover();
    await item.getByRole("button", { name: /^Play Chosen Piece Number 1 / }).click();
    await expect(page).toHaveURL(/\/$/);
    const creator = (await item.getByRole("link", { name: "Maria Silva Hoxhaj" }).boundingBox())!;
    expect(creator.height, "the creator's target").toBeGreaterThanOrEqual(24);
    await item.click({ position: { x: 60, y: 90 } });
    await expect(page).toHaveURL(/\/track\/pick-1$/);
  });
});

for (const [width, height] of [[1280, 900], [360, 800]] as const) {
  test(`axe finds nothing on the home page at ${width}, still and playing`, async ({ page }) => {
    await mocks(page);
    await page.setViewportSize({ width, height });
    await page.goto("/");
    await expect(hero(page)).toBeVisible();
    await expect(page.getByRole("list", { name: "New tracks" })).toBeVisible();
    expect((await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze()).violations).toEqual([]);
    await hero(page).getByRole("button", { name: /^Play Midnight Ferry/ }).click();
    await expect(page.getByRole("region", { name: "Player" })).toBeVisible();
    expect((await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze()).violations).toEqual([]);
  });
}

test("no sideways scroll from 320 to 1920, with a long title, nor at 200% text", async ({ page }) => {
  await mocks(page, { top: [track("top-1", "An Uncommonly Long Title For A Piece About Counterrevolutionaries And Rain"), ...TOP.slice(1)] });
  await page.setViewportSize({ width: 320, height: 800 });
  await page.goto("/");
  await expect(page.getByRole("region", { name: /^An Uncommonly Long Title/ })).toBeVisible();
  for (const width of [320, 352, 390, 420, 640, 799, 800, 1024, 1099, 1100, 1152, 1280, 1920]) {
    await page.setViewportSize({ width, height: 800 });
    await twoFrames(page);
    expect(await overflow(page), `at ${width}`).toBeLessThanOrEqual(0);
  }
  await page.evaluate(() => { document.documentElement.style.fontSize = "200%"; });
  for (const width of [390, 800, 1280]) {
    await page.setViewportSize({ width, height: 800 });
    await twoFrames(page);
    expect(await overflow(page), `at ${width} and 200% text`).toBeLessThanOrEqual(0);
  }
});
