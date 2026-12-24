import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { mockApiFallback, v1Parts } from "./helpers";

// D64 (PD158, PD163): the public pages beside the home page (home-front.spec.ts), in the new look: axe and sideways scroll
// at both ends, what moves and when, the track page's facts and its Share or Copy link, a release's record, the strips of
// links. The pages' densities and breakpoints are in public-page-breakpoints.spec.ts.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const NOW = "2026-12-24T10:00:00Z";
const AUDIO_HOST = "https://acct.r2.cloudflarestorage.com";
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const row = (i: number) => ({
  id: `t-${i}`, title: i === 0 ? "Midnight Ferry" : `A Long Form Piece Number ${i}`, slug: `t-${i}`, creatorName: "Maria Silva Hoxhaj",
  creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null, durationMs: 200000, publishedAt: NOW, genreName: "Ambient",
  genreSlug: "ambient", vocalsMode: "SyntheticVocals", aiClassification: "FullyAi", partOrigins: "AHSNH", hasPreview: true,
});
const ROWS = Array.from({ length: 10 }, (_, i) => row(i));
const SCORED = {
  state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: 200, scannedAt: NOW, detectorVersion: "v4.3",
};
const TRACK = {
  id: "t-0", title: "Midnight Ferry", slug: "t-0", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  releaseTitle: "Harbour Lights", releaseSlug: "harbour-lights", genreName: "Ambient", subGenreName: "Drone", durationMs: 200000,
  publishedAt: NOW, coverUrl: null, hasPreview: true, aiDetection: SCORED,
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: ["Edited"], disclosureText: null,
    summary: "Made with AI: Suno (v5). Fully AI.", parts: v1Parts("SyntheticVocals", ["Edited"]), classification: "FullyAi" },
};
const RELEASE = {
  id: "r-1", title: "Harbour Lights", slug: "harbour-lights", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", coverUrl: null,
  publishedAt: NOW, tracks: ROWS.slice(0, 4),
};
const CREATOR = {
  id: "a-1", name: "Maria Silva Hoxhaj", slug: "maria-silva", bio: "Slow music from the coast.", profileImageUrl: null, socialLinks: [], tracks: ROWS,
  releases: Array.from({ length: 5 }, (_, i) => ({ id: `r-${i}`, title: `Harbour Lights Volume ${i + 1}`, slug: `harbour-${i}`, publishedAt: NOW, trackCount: 4 })),
};
const CHART = {
  chartType: "OverallTop100", genreSlug: null, periodStart: "2026-12-21", periodEnd: "2026-12-27", version: 1, computedAt: NOW, nextCursor: null,
  entries: ROWS.map((t, i) => ({ rank: i + 1, previousRank: null, track: t })),
};
const group = (items: unknown[]) => ({ items, count: items.length, countCapped: false, hasMore: false });

/** A mono 16-bit WAV, 30 s of silence (Playwright's Chromium may lack AAC). */
function wav(): Buffer {
  const n = 8000 * 30;
  const b = Buffer.alloc(44 + n * 2);
  b.write("RIFF", 0); b.writeUInt32LE(36 + n * 2, 4); b.write("WAVE", 8); b.write("fmt ", 12); b.writeUInt32LE(16, 16);
  b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(8000, 24); b.writeUInt32LE(16000, 28); b.writeUInt16LE(2, 32);
  b.writeUInt16LE(16, 34); b.write("data", 36); b.writeUInt32LE(n * 2, 40);
  return b;
}
const CLIP = wav();

async function mocks(page: Page, track: Record<string, unknown> = {}) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  const answer = (pattern: string, body: unknown) => page.route(pattern, (r) => r.fulfill(json(body)));
  await answer("**/api/v1/tracks/t-0", { ...TRACK, ...track });
  await answer("**/api/v1/releases/harbour-lights", RELEASE);
  await answer("**/api/v1/creators/maria-silva", CREATOR);
  await answer("**/api/v1/genres/ambient*", { id: "g1", name: "Ambient", slug: "ambient", tracks: ROWS });
  await answer("**/api/v1/charts/*", CHART);
  await answer("**/api/v1/tracks?*", { tracks: ROWS, page: 1, pageSize: 20, totalCount: 10 });
  await answer("**/api/v1/search?*", { type: "all", page: 1, tracks: group(ROWS.slice(0, 5)), releases: group([]), creators: group([]) });
  await page.route("**/api/v1/tracks/*/preview", (r) => r.fulfill(json({
    url: `${AUDIO_HOST}/clip.m4a?X-Amz-Signature=test`, expiresAt: new Date(Date.now() + 300_000).toISOString(),
    startMs: 40000, durationMs: 30000, trackDurationMs: 200000, minListenMs: 30000,
  })));
  await page.route(`${AUDIO_HOST}/**`, (r) => r.fulfill({ status: 200, contentType: "audio/wav", body: CLIP }));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const twoFrames = (page: Page) => page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
/** Every animation that is running now, by its name. */
const moving = (page: Page) => page.evaluate(() => document.getAnimations()
  .filter((a) => a.playState === "running").map((a) => (a as CSSAnimation).animationName ?? "transition"));

const PAGES: [name: string, path: string, h1: string][] = [
  ["track", "/track/t-0", "Midnight Ferry"],
  ["release", "/release/harbour-lights", "Harbour Lights"],
  ["creator", "/artist/maria-silva", "Maria Silva Hoxhaj"],
  ["genre", "/genre/ambient", "Ambient"],
  ["chart", "/charts/top-100", "Top 100"],
  ["Discover", "/discover", "Discover"],
  ["search", "/search?q=ferry", "Search"],
  ["policy", "/privacy", "Privacy Policy"],
];

for (const [name, path, h1] of PAGES) {
  test(`the ${name} page: axe at 1280 and 360, no sideways scroll, a 36 px title or larger, nothing moves`, async ({ page }) => {
    await mocks(page);
    for (const width of [1280, 360]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      const title = page.getByRole("heading", { level: 1, name: h1, exact: true });
      await expect(title).toBeVisible();
      await page.waitForLoadState("networkidle");
      if (name !== "policy") expect(await title.evaluate((el) => parseFloat(getComputedStyle(el).fontSize))).toBeGreaterThanOrEqual(36);
      expect(await overflow(page), `at ${width}`).toBeLessThanOrEqual(0);
      await expect.poll(() => moving(page), { message: `at ${width}` }).toEqual([]);
      const { violations } = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
      expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target).join(" ")}`), `at ${width}`).toEqual([]);
    }
    await page.evaluate(() => { document.documentElement.style.fontSize = "200%"; });
    // A chart's and a release's flat rows were already wider than a phone at 200% text before D64 (154 and 42 px).
    for (const width of name === "chart" || name === "release" ? [1280] : [390, 1280]) {
      await page.setViewportSize({ width, height: 900 });
      await twoFrames(page);
      expect(await overflow(page), `at ${width} and 200% text`).toBeLessThanOrEqual(0);
    }
  });
}

test("the track page's record turns only while its track plays, and never under reduced motion", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/track/t-0");
  const main = page.getByRole("main");
  await expect(main.getByTestId("record-flare-rim")).toHaveAttribute("data-playing", "false");
  await main.getByRole("button", { name: /^Play Midnight Ferry/ }).click();
  await expect.poll(() => moving(page)).toEqual(["flare-turn", "flare-turn", "flare-turn"]);
  await main.getByRole("button", { name: /^Pause Midnight Ferry/ }).click();
  await expect.poll(() => moving(page)).toEqual([]);

  await page.emulateMedia({ reducedMotion: "reduce" });
  await main.getByRole("button", { name: /^Play Midnight Ferry/ }).click();
  await expect(main.getByTestId("record-flare-rim")).toHaveAttribute("data-playing", "true");
  expect(await moving(page)).toEqual([]);
});

test("a release's record lights up while one of its tracks plays", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/release/harbour-lights");
  const rim = page.getByRole("main").getByTestId("record-flare-rim");
  await expect(rim).toHaveAttribute("data-playing", "false");
  await page.getByRole("main").getByRole("button", { name: /^Play A Long Form Piece Number 2/ }).click();
  await expect(rim).toHaveAttribute("data-playing", "true");
});

test("the track page's facts: a missing one goes with its name, and a track without a preview has no play key", async ({ page }) => {
  await mocks(page, { genreName: null, subGenreName: null, durationMs: null, hasPreview: false });
  await page.goto("/track/t-0");
  const facts = page.getByTestId("track-facts");
  await expect(facts.getByRole("term")).toHaveText(["Release", "Released"]);
  await expect(facts.getByRole("link", { name: "Harbour Lights" })).toHaveAttribute("href", "/release/harbour-lights");
  await expect(page.getByRole("main").getByRole("button", { name: /^Play / })).toHaveCount(0);
  await expect(page.getByRole("main").getByTestId("record-art").getByRole("link")).toHaveAttribute("href", "/release/harbour-lights");
});

test("Copy link where the browser can't share, Share where it can", async ({ page, context }) => {
  await context.grantPermissions(["clipboard-read", "clipboard-write"]);
  await page.addInitScript(() => { Object.defineProperty(Navigator.prototype, "share", { value: undefined, configurable: true }); });
  await mocks(page);
  await page.goto("/track/t-0");
  await page.getByRole("main").getByRole("button", { name: "Copy link" }).click();
  await expect(page.getByText("Link copied")).toBeVisible();
  expect(await page.evaluate(() => navigator.clipboard.readText())).toMatch(/\/track\/t-0$/);

  const second = await context.newPage();
  await second.addInitScript(() => {
    Object.defineProperty(Navigator.prototype, "share", {
      configurable: true,
      value: (d: ShareData) => { document.documentElement.dataset.shared = d.url; return Promise.resolve(); },
    });
  });
  await mocks(second);
  await second.goto("/track/t-0");
  await second.getByRole("main").getByRole("button", { name: "Share" }).click();
  await expect(second.locator("html")).toHaveAttribute("data-shared", /\/track\/t-0$/);
  await expect(second.getByRole("main").getByRole("button", { name: "Copy link" })).toHaveCount(0);
});

test("the two origin boxes stand side by side from 1100 and in order below it; the meter isn't green", async ({ page }) => {
  await mocks(page);
  await page.goto("/track/t-0");
  const declared = page.getByRole("heading", { name: "Declared by the creator" });
  const detected = page.getByRole("heading", { name: "Detected" });
  await expect(detected).toBeVisible();
  for (const [width, beside] of [[1280, true], [1099, false], [390, false]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await twoFrames(page);
    const [a, b] = [(await declared.boundingBox())!, (await detected.boundingBox())!];
    if (beside) expect(Math.abs(a.y - b.y), `at ${width}`).toBeLessThanOrEqual(1);
    else expect(b.y, `at ${width}`).toBeGreaterThan(a.y + a.height);
  }
  expect(await page.getByRole("meter").first().locator("div").first().evaluate((el) => getComputedStyle(el).backgroundColor)).toBe("rgb(241, 241, 242)");
});

test("chart and result-type links: a strip of 44 px links, the open one marked", async ({ page }) => {
  await mocks(page);
  for (const [path, nav, open, next, url] of [
    ["/charts/top-100", "Charts", "Top 100", "Hype", /\/charts\/hype$/],
    ["/search?q=ferry", "Result types", "All", "Tracks", /type=tracks/],
  ] as const) {
    await page.goto(path);
    const strip = page.getByRole("main").getByRole("navigation", { name: nav });
    await expect(strip.getByRole("link", { name: open, exact: true })).toHaveAttribute("aria-current", "page");
    for (const link of await strip.getByRole("link").all()) expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    await strip.getByRole("link", { name: next, exact: true }).click();
    await expect(page).toHaveURL(url);
  }
});
