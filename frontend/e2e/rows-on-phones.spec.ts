import { test, expect, type Browser, type Locator, type Page } from "@playwright/test";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// D69 (PD196, PP1, PP2, PD180): track rows on phones. A cover stays visible under its play control, which on a touch
// screen is always there; a chart's title has room, as the movement sits under the rank; and with enlarged text a row takes
// two lines instead of running past the screen.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const NOW = "2026-12-24T09:00:00Z";
const COVERS = { white: "https://cdn.test/covers/white.svg", black: "https://cdn.test/covers/black.svg" };
const track = (i: number, title: string, cover: keyof typeof COVERS) => ({
  id: `t-${i}`, title, slug: `piece-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: COVERS[cover],
  durationMs: 200000, publishedAt: NOW, genreName: "Ambient", genreSlug: "ambient", vocalsMode: "SyntheticVocals", aiClassification: "FullyAi",
  partOrigins: "AHSNH", hasPreview: true,
});
const TRACKS = [track(0, "Midnight Ferry", "white"), track(1, "Slow Tide", "black"), track(2, "A Long Form Piece With A Long Name", "white")];
const ENTRIES = TRACKS.map((t, i) => ({ rank: [1, 2, 100][i], previousRank: [3, null, 88][i], track: t }));
const CHART = { chartType: "OverallTop100", genreSlug: null, periodStart: "2026-12-14", periodEnd: "2026-12-20", version: 1, computedAt: NOW, nextCursor: null,
  entries: ENTRIES };
const RELEASE = { id: "r1", title: "Harbour Lights", slug: "harbour-lights", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", publishedAt: NOW,
  coverUrl: null, tracks: TRACKS };
const CREATOR = { id: "c1", name: "Maria Silva Hoxhaj", slug: "maria-silva", bio: null, profileImageUrl: null, headerImageUrl: null, socialLinks: [], releases: [],
  tracks: TRACKS };
const group = <T,>(items: T[]) => ({ items, count: items.length, countCapped: false, hasMore: false });

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  for (const [colour, url] of Object.entries(COVERS)) {
    await page.route(url, (r) => r.fulfill({ status: 200, contentType: "image/svg+xml",
      body: `<svg xmlns="http://www.w3.org/2000/svg" width="640" height="640"><rect width="640" height="640" fill="${colour}"/></svg>` }));
  }
  await page.route("**/api/v1/charts/*", (r) => r.fulfill(json(CHART)));
  await page.route("**/api/v1/releases/harbour-lights", (r) => r.fulfill(json(RELEASE)));
  await page.route("**/api/v1/creators/maria-silva", (r) => r.fulfill(json(CREATOR)));
  await page.route("**/api/v1/genres/ambient", (r) => r.fulfill(json({ id: "g1", name: "Ambient", slug: "ambient", tracks: TRACKS })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await page.route("**/api/v1/search?*", (r) => r.fulfill(json({ type: "all", page: 1, tracks: group(TRACKS),
    releases: group([{ id: "r1", title: "Harbour Lights", slug: "harbour-lights", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva", coverUrl: null, publishedAt: NOW }]),
    creators: group([]) })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const rowOf = (page: Page, title: string) => page.getByRole("listitem").filter({ has: page.getByRole("link", { name: title, exact: true }) });
const titleOf = (page: Page, title: string) => page.getByRole("link", { name: title, exact: true });

/** The colours on the screen at these places of an element, in CSS px from its top left corner. */
async function pixels(page: Page, el: Locator, places: [number, number][]): Promise<number[][]> {
  const png = (await el.screenshot({ animations: "disabled" })).toString("base64");
  const width = (await el.boundingBox())!.width;
  return page.evaluate(async ({ png, width, places }) => {
    const img = new Image();
    img.src = `data:image/png;base64,${png}`;
    await img.decode();
    const canvas = document.createElement("canvas");
    canvas.width = img.width; canvas.height = img.height;
    const c = canvas.getContext("2d")!;
    c.drawImage(img, 0, 0);
    const scale = img.width / width;
    return places.map(([x, y]) => Array.from(c.getImageData(Math.round(x * scale), Math.round(y * scale), 1, 1).data.slice(0, 3)));
  }, { png, width, places });
}
const luminance = (rgb: number[]) => {
  const [r, g, b] = rgb.map((v) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const contrast = (a: number[], b: number[]) => {
  const [high, low] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (high + 0.05) / (low + 0.05);
};

async function phone(browser: Browser, origin: string, width: number): Promise<Page> {
  const context = await browser.newContext({ hasTouch: true, isMobile: true, viewport: { width, height: 844 }, baseURL: origin });
  return context.newPage();
}

/** With the play control shown: the cover's corners keep its colour, the target is 44 px, and the icon stands out from its disc. */
async function expectCoverAndControl(page: Page, title: string, colour: number[]) {
  const row = rowOf(page, title);
  const play = row.getByRole("button", { name: `Play ${title} by Maria Silva Hoxhaj` });
  await expect(play).toHaveCSS("opacity", "1");
  const cover = row.locator("img").first();
  await expect.poll(() => cover.evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth > 0)).toBe(true);
  // Inside the 6 px corner radius; the disc is 28 px across in the middle of the 40 px cover.
  const corners = await pixels(page, cover, [[4, 4], [36, 4], [4, 36], [36, 36]]);
  for (const c of corners) expect(c, `a corner of ${title}'s cover`).toEqual(colour);
  const box = (await play.boundingBox())!;
  expect(Math.round(box.width)).toBe(44);
  expect(Math.round(box.height)).toBe(44);
  // The triangle's inside (its outline is drawn around it), against the disc's edge: 11 px from its middle.
  const iconColour = await play.locator("svg").evaluate((svg) => getComputedStyle(svg).color.match(/[\d.]+/g)!.slice(0, 3).map(Number));
  const [disc] = await pixels(page, cover, [[20, 9]]);
  expect(contrast(iconColour, disc), `icon against its disc on ${title}`).toBeGreaterThanOrEqual(3);
}

for (const width of [390, 360]) {
  test(`at ${width} a cover keeps its colour under the play control, by touch and by mouse`, async ({ page, browser, baseURL }) => {
    const touch = await phone(browser, baseURL ?? "", width);
    await mocks(touch);
    await touch.goto("/charts/top-100");
    await expectCoverAndControl(touch, "Midnight Ferry", [255, 255, 255]);
    await expectCoverAndControl(touch, "Slow Tide", [0, 0, 0]);
    await touch.context().close();

    await mocks(page);
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/charts/top-100");
    await rowOf(page, "Midnight Ferry").hover();
    await expectCoverAndControl(page, "Midnight Ferry", [255, 255, 255]);
    await rowOf(page, "Slow Tide").hover();
    await expectCoverAndControl(page, "Slow Tide", [0, 0, 0]);
  });
}

test("the focus ring goes around the whole 44 px play control", async ({ page }) => {
  await mocks(page);
  await page.goto("/charts/top-100");
  const play = page.getByRole("button", { name: "Play Midnight Ferry by Maria Silva Hoxhaj" });
  await expect(play).toHaveCSS("opacity", "0");
  for (let i = 0; i < 40 && !(await play.evaluate((el) => el === document.activeElement)); i++) await page.keyboard.press("Tab");
  await expect(play).toBeFocused();
  await expect(play).toHaveCSS("opacity", "1");
  expect(await play.evaluate((el) => getComputedStyle(el).boxShadow)).not.toBe("none");
});

test("a chart on a phone: the movement is under the rank, and the title has room", async ({ page }) => {
  await mocks(page);
  for (const [width, least] of [[390, 130], [360, 100]] as const) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/charts/top-100");
    const title = titleOf(page, "Midnight Ferry");
    await expect(title).toBeVisible();
    const column = await title.evaluate((el) => el.closest(".\\@container")!.getBoundingClientRect().width);
    expect(column, `the text column at ${width}`).toBeGreaterThanOrEqual(least);
    if (width === 390) expect(await title.evaluate((el) => el.scrollWidth <= el.clientWidth), "the title is whole").toBe(true);
    const place = rowOf(page, "Midnight Ferry").getByTestId("chart-place");
    await expect(place).toHaveText("1Up from 32");
    const rank = (await place.getByText("1", { exact: true }).boundingBox())!;
    const moved = (await place.getByText("2", { exact: true }).boundingBox())!;
    expect(moved.y, "the movement is below the rank").toBeGreaterThanOrEqual(rank.y + rank.height - 1);
    expect(await overflow(page)).toBeLessThanOrEqual(0);
  }
  // From page-md they stand side by side, as before.
  await page.setViewportSize({ width: 800, height: 844 });
  const place = rowOf(page, "Midnight Ferry").getByTestId("chart-place");
  const rank = (await place.getByText("1", { exact: true }).boundingBox())!;
  const moved = (await place.getByText("2", { exact: true }).boundingBox())!;
  expect(moved.x).toBeGreaterThanOrEqual(rank.x + rank.width);
});

const enlargeText = (page: Page, percent: number) => page.addInitScript((size) => {
  document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = size; });
}, `${percent}%`);

// Between normal and 200% the row used to stay on one line until nothing was left for the title (PD212).
for (const percent of [125, 150, 175]) {
  test(`at ${percent}% text the title on a chart and a release can still be read, at 390 and 360`, async ({ page }) => {
    await enlargeText(page, percent);
    await mocks(page);
    for (const width of [390, 360]) {
      await page.setViewportSize({ width, height: 844 });
      for (const path of ["/charts/top-100", "/release/harbour-lights"]) {
        await page.goto(path);
        const title = titleOf(page, "Midnight Ferry");
        await expect(title).toBeVisible();
        expect((await title.boundingBox())!.width, `${path} at ${width}`).toBeGreaterThanOrEqual(64);
        expect(await overflow(page)).toBeLessThanOrEqual(0);
      }
    }
  });
}

for (const [name, path] of [["a chart", "/charts/top-100"], ["a release", "/release/harbour-lights"], ["a creator", "/artist/maria-silva"],
  ["a genre", "/genre/ambient"], ["the search page", "/search?q=ferry"]] as const) {
  test(`at 200% text on a 390 px phone ${name} doesn't scroll sideways, and every control in a row can be seen`, async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await enlargeText(page, 200);
    await mocks(page);
    await page.goto(path);
    const title = titleOf(page, "Midnight Ferry").first();
    await expect(title).toBeVisible();
    expect(await overflow(page), `sideways scroll on ${path}`).toBeLessThanOrEqual(0);
    const row = rowOf(page, "Midnight Ferry").first();
    const text = (await title.boundingBox())!;
    const middles: number[] = [];
    for (const control of [/^Play Midnight Ferry/, "How Midnight Ferry was made", "More actions for Midnight Ferry"]) {
      const button = row.getByRole("button", { name: control });
      await expect(button).toHaveCSS("opacity", "1");
      const box = (await button.boundingBox())!;
      expect(box.y, `${control} is under the title`).toBeGreaterThanOrEqual(text.y + text.height - 1);
      expect(box.x + box.width).toBeLessThanOrEqual(390);
      middles.push(Math.round(box.y + box.height / 2));
    }
    expect(Math.max(...middles) - Math.min(...middles), "the controls share one line").toBeLessThanOrEqual(1);
    for (const cover of await row.locator("img").all()) await expect(cover).toBeHidden();
  });
}
