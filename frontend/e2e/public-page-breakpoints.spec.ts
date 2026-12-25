import { test, expect, type Page } from "@playwright/test";
import { genreOptionsOf, LANDING, LISTENER_TOKEN, loginAs, mockApiFallback, mockGenreOptions } from "./helpers";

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
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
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

// D24 P4 replaced "the filter bar wraps below 800": below page-md the filters now live in a bottom sheet behind a
// "Filters" button. D37 (AI4) added the fourth filter, "AI use" since D48 (PD91), and D53 (L5) the fifth, Released: from
// 800 to 1099 the six selects sit in three columns (Genre, Made with and Vocals, then AI use, Released and Sort); from
// 1100 the five filters share one row and Sort
// is in the list's header, filtered or not (PD88, PD97, e2e/discover-ai-use.spec.ts).
test("Discover: a Filters button below 800, three columns of selects from 800, nothing scrolls sideways at 320", async ({ page }) => {
  await mocks(page);
  for (const [width, sheet] of [[320, true], [360, true], [799, true], [800, false]] as const) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
    if (sheet) {
      await expect(page.getByRole("button", { name: "Filters" }), `Filters button at ${width}`).toBeVisible();
      await expect(page.getByRole("combobox", { name: "Genre" }), `no inline select at ${width}`).toBeHidden();
    } else {
      await expect(page.getByRole("button", { name: "Filters" })).toBeHidden();
      const top = async (name: string) => Math.round((await page.getByRole("combobox", { name }).boundingBox())?.y ?? -1);
      const first = await Promise.all(["Genre", "Made with", "Vocals"].map(top));
      const second = await Promise.all(["AI use", "Released", "Sort"].map(top));
      expect(new Set(first).size, `Genre, Made with and Vocals in one row at ${width}`).toBe(1);
      expect(new Set(second).size, `AI use, Released and Sort in one row at ${width}`).toBe(1);
      expect(second[0], `the second row sits below the first at ${width}`).toBeGreaterThan(first[0]);
    }
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

const TWENTY = Array.from({ length: 20 }, (_, i) => ({
  ...TRACK(i), durationMs: 200000 + i * 1000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Ambient", genreSlug: "ambient", vocalsMode: null,
}));

test("Discover: the filter row's right edge meets the list's at 1280 and 1920", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  for (const width of [1280, 1920]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
    const filters = await page.getByRole("group", { name: "Filters" }).boundingBox();
    const list = await page.getByRole("list", { name: "Tracks" }).boundingBox();
    expect(filters && list, "both measured").toBeTruthy();
    expect(Math.abs((filters!.x + filters!.width) - (list!.x + list!.width)), `right edges at ${width}`).toBeLessThanOrEqual(1);
  }
});

// PD157: the Length label and the lengths under it are right-aligned in one 48 px column, so their right edges meet.
// Measured on the text itself, not on its box.
test("Discover at 1280: the Length label and its values end at the same edge", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
  const textRight = (el: Element) => {
    const range = document.createRange();
    range.selectNodeContents(el.lastChild ?? el);
    return range.getBoundingClientRect().right;
  };
  const label = await page.getByTestId("track-list-header").getByText("Length", { exact: true }).evaluate(textRight);
  const values = page.getByRole("list", { name: "Tracks" }).locator(":scope > li").getByText(/^Length \d+:\d\d$/);
  await expect(values).toHaveCount(20);
  for (const right of await values.evaluateAll((els) => els.map((el) => {
    const range = document.createRange();
    range.selectNodeContents(el.lastChild ?? el);
    return range.getBoundingClientRect().right;
  }))) expect(Math.abs(right - label), `label ends at ${label}, a value at ${right}`).toBeLessThanOrEqual(1);
});

async function discoverDensity(page: Page, path = "/discover") {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto(path);
  await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
  return page.getByRole("list", { name: "Tracks" }).locator(":scope > li").evaluateAll((rows) => ({
    pitch: Math.round(rows[1].getBoundingClientRect().top - rows[0].getBoundingClientRect().top),
    above: rows.filter((r) => r.getBoundingClientRect().bottom <= window.innerHeight).length,
    top: Math.round(rows[0].getBoundingClientRect().top),
  }));
}

// D26 (PD40, DP13, DP14) measured at 1280x900: the list started at y = 338 (D24, 9 rows). The count moved into the column
// header row (294), the compact top padding (278), the title block's space-y-1 (274) and the filter row's mt-3 (270):
// 11 rows fit whole. 56 px rows plus a 1 px hairline, nothing taller crept in.
// D48 (PD88, DA3, DA4) measured at 1280x900: Sort moved into the list's header row, whose 44 px control makes that row
// 53 px instead of 25 (list top 298); the list wrapper's page-lg:mt-3 (302) and the filter row's page-lg:mt-4 (306) put
// the spacing on the grid, and 10 rows fit whole. PD40 allows 10, recorded.
// D54 (PD122) measured at 1280x900: the facet names moved inside the filter triggers, so the 24 px label line is gone
// (306 - 24 = 282). 10 rows fit whole (282 + 10 x 57 = 852); an eleventh needs the list to start at 273 or higher.
// D58 (PD131) measured at 1280x900: the five-lines key (one sentence, its four swatches and a link, PD156) sits before the
// list, 16 px plus the 8 px gap (282 + 24 = 306). 10 rows still fit whole (306 + 9 x 57 + 56 = 875; PD40 allows 10).
// D62 (N54) measured at 1280x900: the filter row shows no hints, so it is 20 px shorter (306 - 20 = 286). 10 rows
// fit whole (286 + 9 x 57 + 56 = 855); an eleventh still needs 273 or higher.
test("Discover: at 1280x900 rows are 56 px plus the hairline and at least 10 of 20 sit above the fold", async ({ page }) => {
  const { pitch, above, top } = await discoverDensity(page);
  expect(pitch).toBe(57);
  expect(above).toBeGreaterThanOrEqual(10);
  expect(top, "the list starts no lower than measured").toBeLessThanOrEqual(286);
});

// PD156: the key's sentence and link make it 784 px long. It stays one 16 px line at 1280 on Discover and on a chart, whose
// column is 736 px (there it takes its smaller gaps), and its link is a 24 px target that doesn't make the line taller.
// The line must end at least 16 px before the column does: text is wider on Linux (11 px over this line), so a line that
// only just fits on one system wraps on another.
test("the five-lines key is one 16 px line at 1280 on Discover and on a chart, with a 24 px link; it wraps at 320", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({
    chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
    computedAt: "2026-11-25T03:15:00Z", nextCursor: null, entries: TWENTY.slice(0, 6).map((track, i) => ({ rank: i + 1, previousRank: null, track })),
  })));
  for (const path of ["/discover", "/charts/top-100"]) {
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto(path);
    const key = page.getByTestId("provenance-lines-key");
    const link = key.getByRole("link", { name: "What the five parts are" });
    await expect(link).toHaveAttribute("href", "/user-manual/index.html#listener-ai-labels");
    await page.evaluate(() => document.fonts.ready);
    const box = (await key.boundingBox())!;
    const linkBox = (await link.boundingBox())!;
    expect(box.height, `one line on ${path}`).toBe(16);
    expect(box.x + box.width - (linkBox.x + linkBox.width), `room to spare on ${path}`).toBeGreaterThanOrEqual(16);
    expect(linkBox.height, `the link's target on ${path}`).toBeGreaterThanOrEqual(24);
    await page.setViewportSize({ width: 320, height: 900 });
    expect((await key.boundingBox())!.height, `wrapped on ${path}`).toBeGreaterThan(16);
    expect(await overflow(page), `no sideways scroll on ${path}`).toBeLessThanOrEqual(0);
  }
});

// D49 (PD97, DB1) measured at 1280x900 with a filter set (one chip or two, the same): Sort is in the header row there
// too, so that row is 53 px instead of 25 (list top 342 in D48, 370 now), and the list wrapper takes page-lg:mt-3 (374).
// D54 (PD122): without the filters' label line the list starts 24 px higher (374 - 24 = 350). 9 rows fit whole, as
// before (350 + 9 x 57 = 863; a tenth needs the list to start at 330 or higher, and the line with the chips alone is
// 44 px plus its margins).
// D58 (PD131): the key before the list adds 24 px (350 + 24 = 374); 9 rows still fit whole (374 + 8 x 57 + 56 = 886).
// D62 (N54): without the hints under the filters the list starts 20 px higher (374 - 20 = 354); 9 rows fit whole (866).
test("Discover: at 1280x900 with a filter set at least 9 of 20 rows sit above the fold", async ({ page }) => {
  const { pitch, above, top } = await discoverDensity(page, "/discover?genre=ambient");
  expect(pitch).toBe(57);
  expect(above).toBeGreaterThanOrEqual(9);
  expect(top, "the filtered list starts no lower than measured").toBeLessThanOrEqual(354);
});

test("Discover at 1280: unfiltered, the count is in the list's header row; with a filter, the line with chips shows and the header says Title, then Sort", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
  const header = page.getByTestId("track-list-header");
  await expect(header.getByText("20 tracks", { exact: true })).toBeVisible();
  await expect(header.getByText("Title", { exact: true })).toHaveCount(0);
  // The standalone result line is hidden at this width, so the only visible "20 tracks" is the header's.
  await expect(page.getByText("20 tracks", { exact: true }).filter({ visible: true })).toHaveCount(1);

  await page.goto("/discover?genre=ambient");
  await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Remove filter Genre: Ambient" })).toBeVisible();
  await expect(page.getByText("20 tracks match", { exact: true })).toBeVisible();
  await expect(header.getByText("Title", { exact: true })).toBeVisible();
  // PD97 (D49): the filtered header row holds Sort too, and the filter row above it holds only the five filters (D53 added Released).
  await expect(header.getByRole("combobox", { name: "Sort" })).toBeVisible();
  await expect(header.getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-sort");
  await expect(page.getByRole("group", { name: "Filters" }).getByRole("combobox")).toHaveCount(5);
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

// D24 P5 (DP9): the public header's links are 44 px targets (project target). Signed out, it has the most links. Checked
// at the reflow widths, and at 390 px with 200 % text (set before the app loads, as a browser setting would be); no
// control may sit past the edge and nothing may scroll sideways. (mobile-header.spec.ts covers the signed-in app header;
// this is the public one.) D69 (PD197): below 640 px the charts, Sign in and For creators are in "Menu" and Sign up is in the
// row. D26 DP15: in a header too narrow for that too (a 390 px phone at 200 % text is 12.2rem), Sign up goes into the Menu.
async function openAt(page: Page, width: number, textSize: string) {
  await page.setViewportSize({ width, height: 800 });
  await page.addInitScript((size) => {
    document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = size; });
  }, textSize);
  await mocks(page);
}

async function headerControls(page: Page) {
  return page.getByRole("banner").locator("a, button").evaluateAll((els) => els
    .filter((el) => getComputedStyle(el).display !== "none" && el.getBoundingClientRect().width > 0)
    .map((el) => ({ name: el.getAttribute("aria-label") ?? el.textContent, height: el.getBoundingClientRect().height, right: el.getBoundingClientRect().right })));
}

for (const [width, textSize, state] of [[320, "100%", "phone"], [360, "100%", "phone"], [390, "200%", "folded"], [1280, "100%", "inline"]] as const) {
  test(`public header at ${width}px and ${textSize} text: ${{ phone: "a Menu beside Sign up", folded: "all in the Menu", inline: "inline" }[state]}, 44 px controls, nothing past the edge, no sideways scroll`, async ({ page }) => {
    await openAt(page, width, textSize);
    await page.goto("/discover");
    const nav = page.getByRole("navigation", { name: "Site navigation" });
    await expect(nav.getByRole("link", { name: "Discover" })).toHaveAttribute("aria-current", "page");
    const menu = page.getByRole("button", { name: "Site menu" });
    await expect(menu).toBeVisible({ visible: state !== "inline" });
    await expect(nav.getByRole("link", { name: "Sign up" })).toBeVisible({ visible: state !== "folded" });
    await expect(nav.getByRole("link", { name: "For creators" })).toBeVisible({ visible: state === "inline" });
    const boxes = await headerControls(page);
    expect(boxes.length).toBeGreaterThanOrEqual({ phone: 5, folded: 4, inline: 6 }[state]);
    for (const b of boxes) {
      if (b.name !== "SynthCrate home") expect(b.height, `${b.name} height`).toBeGreaterThanOrEqual(44);
      expect(b.right, `${b.name} past the edge`).toBeLessThanOrEqual(width);
    }
    expect(await overflow(page), "no sideways scroll").toBeLessThanOrEqual(0);
  });
}

test("public header at 390px and 200% text: the Menu holds the three charts, Sign in, Sign up and For creators, and Sign up navigates", async ({ page }) => {
  await openAt(page, 390, "200%");
  await page.goto("/discover");
  await page.getByRole("button", { name: "Site menu" }).click();
  const menu = page.getByRole("menu");
  await expect(menu).toBeVisible();
  await expect(menu.getByRole("menuitem")).toHaveText(["Top 100", "Hype", "Staff picks", "Sign in", "Sign up", "For creators"]);
  for (const item of await menu.getByRole("menuitem").all()) {
    expect((await item.boundingBox())?.height ?? 0).toBeGreaterThanOrEqual(44);
  }
  await menu.getByRole("menuitem", { name: "Sign up" }).click();
  await expect(page).toHaveURL(/\/register$/);
});

test("public header signed in at 390px and 200% text: no fold, the account menu shows, nothing scrolls sideways", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 800 });
  await mockApiFallback(page);
  await loginAs(page, LISTENER_TOKEN, "lena@example.com", LANDING.listener);
  await page.addInitScript(() => {
    document.addEventListener("DOMContentLoaded", () => { document.documentElement.style.fontSize = "200%"; });
  });
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: CREATOR.tracks, page: 1, pageSize: 20, totalCount: CREATOR.tracks.length })));
  await page.goto("/discover");
  await expect(page.getByRole("button", { name: "Account menu" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Site menu" })).toHaveCount(0);
  for (const b of await headerControls(page)) {
    expect(b.right, `${b.name} past the edge`).toBeLessThanOrEqual(390);
  }
  expect(await overflow(page), "no sideways scroll").toBeLessThanOrEqual(0);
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

// N27 (D54): at 399 px both marks showed, because the wordmark hid below 399 and the monogram from 400.
test("the header shows exactly one brand mark at 398, 399, 400 and 401", async ({ page }) => {
  await mocks(page);
  for (const [width, mark] of [[398, "S"], [399, "S"], [400, "SynthCrate"], [401, "SynthCrate"]] as const) {
    await page.setViewportSize({ width, height: 800 });
    await page.goto("/discover");
    const brand = page.getByRole("link", { name: "SynthCrate home" }).first();
    await expect(brand).toBeVisible();
    await expect(brand.locator("span").filter({ visible: true }), `one mark at ${width}`).toHaveText([mark]);
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

// D58 (PD131): Discover and a chart whose rows draw the five lines (in the Parts column from page-lg on Discover, under
// the creator elsewhere) never scroll sideways.
test("Discover and a chart with the five lines: no sideways scroll at 320, 390, 768 and 1280", async ({ page }) => {
  await mocks(page);
  const lined = TWENTY.map((t) => ({ ...t, partOrigins: "AHSNH" }));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: lined, page: 1, pageSize: 20, totalCount: 20 })));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({
    chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
    computedAt: "2026-11-25T03:15:00Z", nextCursor: null, entries: lined.slice(0, 6).map((track, i) => ({ rank: i + 1, previousRank: null, track })),
  })));
  for (const path of ["/discover", "/charts/top-100"]) {
    await page.setViewportSize({ width: 320, height: 900 });
    await page.goto(path);
    await expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();
    for (const width of [320, 390, 768, 1280]) {
      await page.setViewportSize({ width, height: 900 });
      await expect(page.getByTestId("provenance-lines").filter({ visible: true }).first()).toBeVisible();
      expect(await overflow(page), `${path} at ${width}`).toBeLessThanOrEqual(0);
    }
  }
});

