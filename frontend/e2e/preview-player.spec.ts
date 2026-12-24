import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

// D60 (PD86, spec §4.4, §4.5): row play and the persistent player. The API is mocked; the presigned link points at an
// R2-like host that this spec answers with a short WAV (Playwright's Chromium may lack AAC; the real clip is checked by
// the backend's ffmpeg test and the CSP run). Both colour schemes run (the projects).

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const NOW = "2026-12-17T10:00:00Z";
const json = (b: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(b) });
const AUDIO_HOST = "https://acct.r2.cloudflarestorage.com";

/** A mono 16-bit WAV with a quiet tone, `seconds` long. */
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

const TRACK = (i: number, hasPreview = true) => ({
  id: `t-${i}`, title: `Piece ${i}`, slug: `piece-${i}`, creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno",
  coverUrl: null, durationMs: 200000, publishedAt: NOW, genreName: null, genreSlug: null, vocalsMode: "Instrumental",
  aiClassification: "FullyAi", hasPreview,
});
const TRACKS = [TRACK(0), TRACK(1, false), TRACK(2)];
const CHART = { chartType: "OverallTop100", genreSlug: null, periodStart: "2026-12-07", periodEnd: "2026-12-13", version: 1, computedAt: NOW,
  nextCursor: null, entries: TRACKS.map((track, i) => ({ rank: i + 1, previousRank: null, track })) };
const TRACK_PAGE = {
  id: "t-0", title: "Piece 0", slug: "piece-0", creatorName: "Maria Silva", creatorSlug: "maria-silva", releaseTitle: "Tidal",
  releaseSlug: "tidal", genreName: null, durationMs: 200000, publishedAt: NOW, provenance: null, coverUrl: null, hasPreview: true,
  aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
    instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
};
const link = (slug: string) => ({
  url: `${AUDIO_HOST}/synthcrate-audio/audio/preview/${slug}/clip.m4a?X-Amz-Signature=test`,
  expiresAt: new Date(Date.now() + 300_000).toISOString(), startMs: 40000, durationMs: 30000, trackDurationMs: 200000,
});

async function mocks(page: Page, previewDelay?: Promise<void>) {
  const requested: string[] = [];
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(CHART)));
  await page.route("**/api/v1/tracks/piece-0", (r) => r.fulfill(json(TRACK_PAGE)));
  await page.route("**/api/v1/tracks/*/preview", async (r) => {
    const slug = new URL(r.request().url()).pathname.split("/").at(-2)!;
    requested.push(slug);
    if (previewDelay) await previewDelay;
    await r.fulfill(json(link(slug)));
  });
  // Ranges answered as R2 does: without them Chromium can't seek, and the position falls back to 0.
  await page.route(`${AUDIO_HOST}/**`, (r) => {
    const range = /^bytes=(\d+)-(\d*)$/.exec(r.request().headers().range ?? "");
    if (!range) return r.fulfill({ status: 200, contentType: "audio/wav", headers: { "Accept-Ranges": "bytes" }, body: CLIP });
    const from = Number(range[1]);
    const to = range[2] ? Math.min(Number(range[2]), CLIP.length - 1) : CLIP.length - 1;
    return r.fulfill({ status: 206, contentType: "audio/wav", body: CLIP.subarray(from, to + 1),
      headers: { "Accept-Ranges": "bytes", "Content-Range": `bytes ${from}-${to}/${CLIP.length}` } });
  });
  return requested;
}

const audioState = (page: Page) => page.evaluate(() => {
  const a = document.querySelector<HTMLAudioElement>('[data-testid="player-audio"]')!;
  return { paused: a.paused, time: a.currentTime, src: a.getAttribute("src"), marker: a.dataset.marker ?? null };
});
const bar = (page: Page) => page.getByRole("region", { name: "Player" });

test("nothing plays until a listener presses play", async ({ page }) => {
  const requested = await mocks(page);
  await page.goto("/charts/top-100");
  await expect(page.getByRole("link", { name: "Piece 0", exact: true })).toBeVisible();
  await page.waitForLoadState("networkidle");
  expect(requested).toEqual([]);
  expect((await audioState(page)).src).toBeNull();
  await expect(bar(page)).toHaveCount(0);
  // A track without a preview has no control at all.
  await expect(page.getByRole("button", { name: /^Play Piece 1/ })).toHaveCount(0);
});

test("play from a chart row, open the track page: the same audio keeps playing and the bar stays", async ({ page }) => {
  const requested = await mocks(page);
  await page.goto("/charts/top-100");
  const row = page.getByRole("listitem").filter({ has: page.getByRole("link", { name: "Piece 0", exact: true }) });
  await row.hover();
  await row.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect(bar(page)).toBeVisible();
  await expect.poll(async () => { const s = await audioState(page); return !s.paused && s.time > 0.3; }).toBe(true);
  expect(requested).toEqual(["piece-0"]);
  await expect(row.getByRole("button", { name: "Pause Piece 0" })).toHaveAttribute("aria-pressed", "true");
  await page.evaluate(() => { document.querySelector<HTMLAudioElement>('[data-testid="player-audio"]')!.dataset.marker = "same"; });
  const before = (await audioState(page)).time;

  await bar(page).getByRole("link", { name: "Piece 0" }).click();
  await expect(page).toHaveURL(/\/track\/piece-0$/);
  await expect(page.getByRole("heading", { level: 1, name: "Piece 0" })).toBeVisible();
  await expect(bar(page)).toBeVisible();
  const after = await audioState(page);
  expect(after.marker, "the same element survived the route change").toBe("same");
  await expect.poll(async () => (await audioState(page)).time).toBeGreaterThan(before);
  expect((await audioState(page)).paused).toBe(false);
  expect(requested, "no second link for the same play").toEqual(["piece-0"]);
});

test("keyboard only: Tab to a row's play button, Space plays and pauses", async ({ page }) => {
  await mocks(page);
  await page.goto("/charts/top-100");
  await expect(page.getByRole("link", { name: "Piece 0", exact: true })).toBeVisible();
  let found = false;
  for (let i = 0; i < 80 && !found; i++) {
    await page.keyboard.press("Tab");
    found = await page.evaluate(() => document.activeElement?.getAttribute("aria-label") === "Play Piece 0 by Maria Silva");
  }
  expect(found, "the play button is reachable with Tab").toBe(true);
  const button = page.getByRole("button", { name: "Play Piece 0 by Maria Silva" });
  await expect(button).toBeVisible();
  expect(await button.evaluate((el) => getComputedStyle(el).opacity)).toBe("1");
  await page.keyboard.press("Space");
  await expect.poll(async () => (await audioState(page)).paused).toBe(false);
  await expect(page.getByRole("button", { name: "Pause Piece 0" }).first()).toBeFocused();
  await page.keyboard.press("Space");
  await expect.poll(async () => (await audioState(page)).paused).toBe(true);
});

test("the bar is one row from page-md and two rows on a phone, without the volume", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  const playWide = (await bar(page).getByRole("button", { name: /^(Pause|Play) Piece 0/ }).boundingBox())!;
  const seekWide = (await bar(page).getByRole("slider", { name: "Preview" }).boundingBox())!;
  expect(Math.abs((playWide.y + playWide.height / 2) - (seekWide.y + seekWide.height / 2))).toBeLessThanOrEqual(4);
  await expect(bar(page).getByRole("slider", { name: "Volume" })).toBeVisible();

  await page.setViewportSize({ width: 390, height: 800 });
  const play = (await bar(page).getByRole("button", { name: /^(Pause|Play) Piece 0/ }).boundingBox())!;
  const seek = (await bar(page).getByRole("slider", { name: "Preview" }).boundingBox())!;
  expect(seek.y, "the seek slider is on the second row").toBeGreaterThanOrEqual(play.y + play.height - 2);
  await expect(bar(page).getByRole("slider", { name: "Volume" })).toBeHidden();
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBe(0);
  // Page content gets room under it: the spacer is as tall as the bar.
  const barBox = (await bar(page).boundingBox())!;
  const spacer = (await page.getByTestId("player-spacer").boundingBox())!;
  expect(spacer.height).toBeGreaterThanOrEqual(barBox.height);
});

test("axe: the open bar and the rows pass WCAG 2.1 AA", async ({ page }) => {
  await mocks(page);
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect(bar(page)).toBeVisible();
  await expect.poll(async () => (await audioState(page)).paused).toBe(false);
  const results = await new AxeBuilder({ page }).include('[data-testid="player-bar"]').include("main").withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
});

// D64: the sliders are channels, green up to a grey key. What a browser paints there can't be read from the DOM, so the
// colours are read from a picture of the slider: at its lit end, on the key, and at its unlit end.
async function sliderColours(page: Page, name: string) {
  const slider = bar(page).getByRole("slider", { name });
  const [value, max] = await slider.evaluate((el: HTMLInputElement) => [Number(el.value), Number(el.max)]);
  const box = (await slider.boundingBox())!;
  const png = (await slider.screenshot()).toString("base64");
  const key = 8 + (box.width - 16) * (value / max);
  return page.evaluate(async ({ png, xs, y }) => {
    const img = new Image();
    // Not a data: URL in fetch, which the CSP refuses; images may be.
    img.src = `data:image/png;base64,${png}`;
    await img.decode();
    const canvas = document.createElement("canvas");
    canvas.width = img.width; canvas.height = img.height;
    const c = canvas.getContext("2d")!;
    c.drawImage(img, 0, 0);
    return xs.map((x) => Array.from(c.getImageData(Math.round(x), Math.round(y), 1, 1).data.slice(0, 3)));
  }, { png, xs: [6, key, box.width - 6], y: box.height / 2 });
}
const luminance = ([r, g, b]: number[]) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

test("the sliders: keyboard steps, a 44 px target, lit up to the key, and the same in forced colours", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect.poll(async () => (await audioState(page)).paused).toBe(false);
  await bar(page).getByRole("button", { name: "Pause Piece 0" }).click();
  const seek = bar(page).getByRole("slider", { name: "Preview" });
  const volume = bar(page).getByRole("slider", { name: "Volume" });
  for (const slider of [seek, volume]) expect((await slider.boundingBox())!.height).toBeGreaterThanOrEqual(44);

  await seek.focus();
  const before = Number(await seek.inputValue());
  for (let i = 0; i < 12; i++) await page.keyboard.press("ArrowRight");
  await expect.poll(async () => Number(await seek.inputValue())).toBeGreaterThanOrEqual(before + 11000);
  await volume.focus();
  await page.keyboard.press("End");
  for (let i = 0; i < 10; i++) await page.keyboard.press("ArrowLeft");
  await expect(volume).toHaveValue("50");
  expect(await volume.evaluate((el) => el.style.getPropertyValue("--range-fill"))).toBe("0.5");
  await volume.blur();

  for (const name of ["Preview", "Volume"]) {
    const [on, key, off] = await sliderColours(page, name);
    expect(on[1], `${name}: green before the key`).toBeGreaterThan(on[0] + 60);
    expect(on[1], `${name}: green before the key`).toBeGreaterThan(on[2] + 60);
    expect(Math.max(...key) - Math.min(...key), `${name}: a grey key`).toBeLessThan(20);
    expect(luminance(key), `${name}: a light key`).toBeGreaterThan(150);
    expect(luminance(off), `${name}: dark after it`).toBeLessThan(40);
  }

  await page.emulateMedia({ forcedColors: "active" });
  for (const name of ["Preview", "Volume"]) {
    const [on, key, off] = await sliderColours(page, name);
    const apart = (a: number[], b: number[]) => a.some((v, i) => Math.abs(v - b[i]) > 60);
    expect(apart(on, key), `${name}: fill and key differ, ${on} and ${key}`).toBe(true);
    expect(apart(on, off), `${name}: fill and channel differ, ${on} and ${off}`).toBe(true);
    expect(apart(key, off), `${name}: key and channel differ, ${key} and ${off}`).toBe(true);
  }
});

test("a preview that can't load says so in a red that can be read", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks/*/preview", (r) => r.fulfill({ status: 500, contentType: "application/json", body: "{}" }));
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect(bar(page).getByRole("alert")).toHaveText("Couldn't load this preview.");
  const results = await new AxeBuilder({ page }).include('[data-testid="player-bar"]').withTags(WCAG_TAGS).analyze();
  expect(results.violations.map((v) => v.id)).toEqual([]);
});

test("reduced motion: the loading spinner doesn't spin", async ({ page }) => {
  let release!: () => void;
  const hold = new Promise<void>((r) => { release = r; });
  await mocks(page, hold);
  await page.emulateMedia({ reducedMotion: "reduce" });
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect(bar(page)).toHaveAttribute("aria-busy", "true");
  const spinner = bar(page).locator("svg.animate-spin, svg[class*='animate-spin']").first();
  await expect(spinner).toBeVisible();
  expect(await spinner.evaluate((el) => getComputedStyle(el).animationName)).toBe("none");
  release();
  await expect(bar(page)).toHaveAttribute("aria-busy", "false");
});

test("a creator auditions their own unpublished track from its page", async ({ page }) => {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  const track = { id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Processed", genreId: null, subGenreId: null,
    publishedAt: null, createdAt: NOW, updatedAt: NOW, originalBytes: 2_400_000, originalContentType: "audio/flac", failureReason: null,
    inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null, hasPreview: true };
  const requested: string[] = [];
  await page.route("**/api/v1/creator/tracks/t1", (r) => r.fulfill(json(track)));
  // The rest of the creator's track page, as in track-genre.spec.ts.
  await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json({ trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0,
    filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0, notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null })));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/creator/tracks/t1/provenance", (r) => r.fulfill(json({ trackId: "t1", provenance: null,
    currentAttestation: { version: 0, text: "I confirm.", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false })));
  await page.route("**/api/v1/creator/tracks/t1/ai-detection", (r) => r.fulfill(json({ state: "NotScanned", aiInvolvementPercent: null,
    verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null,
    scannedAt: null, detectorVersion: null, reviewRequest: null, canRequestReview: false })));
  await page.route("**/api/v1/creator/tracks/t1/preview", (r) => { requested.push("creator"); return r.fulfill(json(link("t1"))); });
  await page.route("**/api/v1/tracks/*/preview", (r) => { requested.push("public"); return r.fulfill(json({ status: 404 }, 404)); });
  await page.route(`${AUDIO_HOST}/**`, (r) => r.fulfill({ status: 200, contentType: "audio/wav", body: CLIP }));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/creator/tracks/t1");
  await page.getByRole("button", { name: "Play Night Drive" }).click();
  await expect(bar(page)).toBeVisible();
  await expect.poll(async () => (await audioState(page)).paused).toBe(false);
  expect(requested).toEqual(["creator"]);
  await expect(bar(page).getByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/creator/tracks/t1");
});
