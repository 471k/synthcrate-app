import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// D48 (PD90, DA1, DA2): every catalog row shows its classification as a small text tag after the title ("Fully AI" /
// "AI-assisted"), and a column the list shows but the row has no value for shows a dash instead of a blank cell. The tag
// must not change the row: 56 px plus the hairline at every width, the title truncating before the tag does. D48-C2: where
// the row's text column is under 9.5rem (152 px), the tag gives way, so it never squeezes the title out. A chart row is
// such a row at 360 (60 px) and from page-lg (128 px). D49 (PD100): release pages carry the label too. The home page's
// rows on a plate (D64) are in home-front.spec.ts.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACK = (i: number) => ({
  id: `t-${i}`, title: `A Long Form Piece With A Long Name Number ${i}`, slug: `long-form-${i}`, creatorName: "Maria Silva Hoxhaj",
  creatorSlug: "maria-silva", generatorName: "Suno", coverUrl: null,
  // Every third row has no genre and no length, as a track has before a genre is chosen and its audio is inspected.
  durationMs: i % 3 === 2 ? null : 200000 + i * 1000, publishedAt: "2026-11-27T00:00:00Z",
  genreName: i % 3 === 2 ? null : "Ambient", genreSlug: i % 3 === 2 ? null : "ambient",
  vocalsMode: "SyntheticVocals", aiClassification: i % 2 === 0 ? "AiAssisted" : "FullyAi",
});
const TWENTY = Array.from({ length: 20 }, (_, i) => TRACK(i));
const CHART = {
  chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
  computedAt: "2026-11-25T03:15:00Z", nextCursor: null,
  entries: TWENTY.slice(0, 6).map((track, i) => ({ rank: i + 1, previousRank: i === 0 ? 3 : null, track })),
};
const GENRE = { id: "g1", name: "Ambient", slug: "ambient", tracks: TWENTY.slice(0, 6) };
// PD100 (D49): a release page's tracks carry the label too. The third has none (no provenance): title only.
const RELEASE = {
  id: "r1", title: "A Very Long Release Title For Narrow Screens", slug: "long-release", creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  publishedAt: "2026-11-27T00:00:00Z", coverUrl: null,
  tracks: TWENTY.slice(0, 6).map((t, i) => ({
    id: t.id, title: t.title, slug: t.slug, durationMs: t.durationMs, generatorName: t.generatorName,
    aiClassification: i === 2 ? null : t.aiClassification,
  })),
};

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TWENTY, page: 1, pageSize: 20, totalCount: 20 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(CHART)));
  await page.route("**/api/v1/genres/ambient", (r) => r.fulfill(json(GENRE)));
  await page.route("**/api/v1/releases/long-release", (r) => r.fulfill(json(RELEASE)));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const rows = (page: Page) => page.getByRole("list", { name: "Tracks" }).locator(":scope > li");
/** The row holding a title, on a list with any name (a chart's list is named after the chart). */
const rowOf = (page: Page, title: string) => page.getByRole("listitem").filter({ has: page.getByRole("link", { name: title, exact: true }) });
const columnWidth = (page: Page, title: string) =>
  page.getByRole("link", { name: title, exact: true }).evaluate((el) => el.closest(".\\@container")!.getBoundingClientRect().width);

test("Discover at 1280: each row shows its tag beside the title, on the title's line, and the pitch stays 57 px", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const first = rows(page).first();
  await expect(first.getByRole("link", { name: TWENTY[0].title })).toBeVisible();
  await expect(rows(page).getByTestId("row-ai-tag")).toHaveCount(20);
  await expect(first.getByTestId("row-ai-tag")).toHaveText("AI-assisted");
  await expect(rows(page).nth(1).getByTestId("row-ai-tag")).toHaveText("Fully AI");

  const title = (await first.getByRole("link", { name: TWENTY[0].title }).boundingBox())!;
  const tag = (await first.getByTestId("row-ai-tag").boundingBox())!;
  expect(tag.x, "the tag follows the title").toBeGreaterThanOrEqual(title.x + title.width);
  expect(Math.abs((tag.y + tag.height / 2) - (title.y + title.height / 2)), "same line as the title").toBeLessThanOrEqual(1);
  expect(tag.height, "shorter than the title's line").toBeLessThan(title.height);

  const pitch = await rows(page).evaluateAll((els) => Math.round(els[1].getBoundingClientRect().top - els[0].getBoundingClientRect().top));
  expect(pitch).toBe(57);
});

test("Discover at 1280: a row with no genre or length shows a dash in those cells, never a blank", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const bare = rows(page).nth(2);
  await expect(bare.getByRole("link", { name: TWENTY[2].title })).toBeVisible();
  await expect(bare.getByText("Genre: not set")).toBeAttached();
  await expect(bare.getByText("Length: not set")).toBeAttached();
  await expect(bare.getByText("—", { exact: true }).filter({ visible: true })).toHaveCount(2);
  // The row with every value has no dash.
  await expect(rows(page).first().getByText("—", { exact: true })).toHaveCount(0);
});

test("Discover at 360: the tag stays whole, the title truncates, the row doesn't grow and nothing scrolls sideways", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/discover");
  const first = rows(page).first();
  const link = first.getByRole("link", { name: TWENTY[0].title });
  await expect(link).toBeVisible();
  const tag = first.getByTestId("row-ai-tag");
  await expect(tag).toBeVisible();
  const box = (await tag.boundingBox())!;
  const row = (await first.boundingBox())!;
  expect(box.x + box.width, "the tag sits inside the row").toBeLessThanOrEqual(row.x + row.width);
  expect(await tag.evaluate((el) => el.scrollWidth <= el.clientWidth + 1), "the tag's text isn't cut").toBe(true);
  expect(await link.evaluate((el) => el.scrollWidth > el.clientWidth), "the long title truncates").toBe(true);
  expect((await link.boundingBox())!.width, "the title keeps room beside the tag").toBeGreaterThanOrEqual(60);
  expect(await columnWidth(page, TWENTY[0].title), "the text column holds the tag and a readable title").toBeGreaterThanOrEqual(152);
  const tops = await rows(page).evaluateAll((els) => els.map((el) => el.getBoundingClientRect().top));
  expect(new Set(tops.slice(1).map((t, i) => Math.round(t - tops[i]))), "56 px plus the hairline for every row").toEqual(new Set([57]));
  expect(await overflow(page)).toBeLessThanOrEqual(0);
});

// D69 (PP2): the movement moved under the rank below page-md, so the column is wider on a phone, but still under 9.5rem.
test("a chart at 360 and 1280: the text column is too narrow for both, so the title stays and the tag gives way", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/charts/top-100");
  const first = rowOf(page, TWENTY[0].title);
  const link = first.getByRole("link", { name: TWENTY[0].title, exact: true });
  for (const width of [360, 1280]) {
    await page.setViewportSize({ width, height: 800 });
    await expect(link).toBeVisible();
    await expect(first.getByTestId("row-ai-tag"), `no tag at ${width}`).toBeHidden();
    const column = await columnWidth(page, TWENTY[0].title);
    expect(column, `the text column is under 9.5rem at ${width}`).toBeLessThan(152);
    expect((await link.boundingBox())!.width, `the title has the whole column at ${width}`).toBeGreaterThanOrEqual(column - 1);
    expect(await overflow(page)).toBeLessThanOrEqual(0);
  }
  // The label is still one tap away, first in the provenance panel.
  await first.getByRole("button", { name: `How ${TWENTY[0].title} was made` }).click();
  await expect(page.getByRole("group", { name: "How this track was made" }).locator("p").first()).toHaveText("AI-assisted");
  await page.keyboard.press("Escape");

  // With room (one column of rows between page-md and page-lg), the same chart shows the tag.
  await page.setViewportSize({ width: 800, height: 800 });
  await expect(first.getByTestId("row-ai-tag")).toBeVisible();
});

// PD100 (D49). A release row has no cover and no creator line, so its text column is wide: 172 / 202 / 226 px at
// 360 / 390 / 414, 580 px at 800 and 520 px from page-lg (the length column shows there). It is never under 9.5rem
// (152 px), so the tag shows at every width measured (PD96's rule, unchanged).
test("a release page shows the tag on each classified row at every width, and the rows keep their height", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/release/long-release");
  const first = rowOf(page, TWENTY[0].title);
  await expect(first.getByRole("link", { name: TWENTY[0].title, exact: true })).toBeVisible();
  for (const width of [360, 390, 414, 800, 1100, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    const column = await columnWidth(page, TWENTY[0].title);
    expect(column, `the text column has room for the tag at ${width}`).toBeGreaterThanOrEqual(152);
    await expect(first.getByTestId("row-ai-tag"), `tag at ${width}`).toBeVisible();
    await expect(first.getByTestId("row-ai-tag")).toHaveText("AI-assisted");
    await expect(rowOf(page, TWENTY[1].title).getByTestId("row-ai-tag")).toHaveText("Fully AI");
    // A track without provenance has no label: the title alone.
    await expect(rowOf(page, TWENTY[2].title).getByTestId("row-ai-tag")).toHaveCount(0);
    const tag = (await first.getByTestId("row-ai-tag").boundingBox())!;
    const title = (await first.getByRole("link", { name: TWENTY[0].title, exact: true }).boundingBox())!;
    expect(title.width, `the title keeps room at ${width}`).toBeGreaterThanOrEqual(60);
    expect(tag.x, "the tag follows the title").toBeGreaterThanOrEqual(title.x + title.width);
    // Rows with a tag and the row without one share the pitch: the tag doesn't make a row taller.
    const tops = await rows(page).evaluateAll((els) => els.map((el) => el.getBoundingClientRect().top));
    expect(new Set(tops.slice(1).map((t, i) => Math.round(t - tops[i]))), `56 px plus the hairline for every row at ${width}`).toEqual(new Set([57]));
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

test("a click on the tag opens the track, like the rest of the row", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const first = rows(page).first();
  await expect(first.getByRole("link", { name: TWENTY[0].title })).toBeVisible();
  // The tag sits under the row's stretched link, so the pointer is used directly: a locator click would wait for the
  // tag itself to receive the event, which it never does (and must not).
  const box = (await first.getByTestId("row-ai-tag").boundingBox())!;
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  await expect(page).toHaveURL(/\/track\/long-form-0$/);
});

for (const [name, path] of [["Discover", "/discover"], ["a chart", "/charts/top-100"], ["a genre page", "/genre/ambient"], ["a release page", "/release/long-release"]] as const) {
  test(`${name} with tags and empty cells passes axe at 1280 and 360`, async ({ page }) => {
    await mocks(page);
    for (const width of [1280, 360]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      await expect(page.getByRole("link", { name: TWENTY[0].title })).toBeVisible();
      // A chart row has no room for the tag at either width (D48-C2); Discover, a genre page and a release page show it at both.
      if (path !== "/charts/top-100") await expect(page.getByTestId("row-ai-tag").first()).toBeVisible();
      const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
      expect(results.violations, `${path} at ${width}\n` + results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
    }
  });
}

// D58 (PD131, PD133): the five lines. A row whose `partOrigins` parses draws them in the Parts column from page-lg on
// Discover (and genre, release, search), and under the creator line below that and on charts and creator pages at
// every width (D58-C3). The strip is aria-hidden and sits under the stretched link.
const LINED = TWENTY.map((t, i) => ({ ...t, partOrigins: i === 3 ? null : "AHSNH" }));
const LINED_CHART = { ...CHART, entries: LINED.slice(0, 6).map((track, i) => ({ rank: i + 1, previousRank: null, track })) };

async function linedMocks(page: Page) {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: LINED, page: 1, pageSize: 20, totalCount: 20 })));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(LINED_CHART)));
}

/** Where a row's creator name ends: the text itself. The link's box is 8 px taller, a 24 px target (D62). */
const creatorTextBottom = (row: ReturnType<typeof rows>) =>
  row.getByRole("link", { name: "Maria Silva Hoxhaj" }).evaluate((el) => {
    const range = document.createRange();
    range.selectNodeContents(el);
    return range.getBoundingClientRect().bottom;
  });
/** The visible five-lines strips in a row. */
const visibleStrips = (row: ReturnType<typeof rows>) => row.getByTestId("provenance-lines").filter({ visible: true });

test("Discover at 1280: the lines are in the Parts column, 40 by 96 px, and the row keeps its 57 px pitch", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const first = rows(page).first();
  await expect(first.getByRole("link", { name: LINED[0].title })).toBeVisible();
  await expect(page.getByTestId("track-list-header").getByText("Parts", { exact: true })).toBeVisible();
  await expect(visibleStrips(first)).toHaveCount(1);
  const strip = (await visibleStrips(first).boundingBox())!;
  expect(Math.round(strip.height)).toBe(40);
  expect(Math.round(strip.width)).toBe(96);
  const cell = (await first.getByTestId("row-parts-cell").boundingBox())!;
  expect(strip.x).toBeGreaterThanOrEqual(cell.x - 0.5);
  // A row without partOrigins: an empty cell, no strip, no placeholder.
  await expect(visibleStrips(rows(page).nth(3))).toHaveCount(0);
  await expect(rows(page).nth(3).getByTestId("row-parts-cell")).toBeEmpty();
  const pitch = await rows(page).evaluateAll((els) => Math.round(els[1].getBoundingClientRect().top - els[0].getBoundingClientRect().top));
  expect(pitch).toBe(57);
  // The key, once, before the list.
  await expect(page.getByTestId("provenance-lines-key")).toHaveCount(1);
  expect((await page.getByTestId("provenance-lines-key").boundingBox())!.y).toBeLessThan((await rows(page).first().boundingBox())!.y);
});

test("Discover at 390: the lines sit under the creator, the text column's width, and the row is 92 px", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/discover");
  const first = rows(page).first();
  await expect(first.getByRole("link", { name: LINED[0].title })).toBeVisible();
  await expect(visibleStrips(first)).toHaveCount(1);
  const strip = (await visibleStrips(first).boundingBox())!;
  expect(strip.y, "under the creator line").toBeGreaterThanOrEqual(await creatorTextBottom(first));
  expect(Math.round(strip.height)).toBe(35);
  expect(Math.abs(strip.width - (await columnWidth(page, LINED[0].title)))).toBeLessThanOrEqual(1);
  // D58: measured row heights at 390: 91 px plus the hairline with the lines, 56 + 1 without (row 3 has none).
  expect(Math.round((await first.boundingBox())!.height)).toBe(92);
  expect(Math.round((await rows(page).nth(3).boundingBox())!.height)).toBe(57);
  // A click on the strip opens the track (it is under the stretched link).
  await page.mouse.click(strip.x + strip.width / 2, strip.y + strip.height / 2);
  await expect(page).toHaveURL(new RegExp(`/track/${LINED[0].slug}$`));
});

test("a chart at 1280 and 390: no Parts column, the lines under the creator at both widths", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/charts/top-100");
  const first = rowOf(page, LINED[0].title);
  await expect(first.getByRole("link", { name: LINED[0].title, exact: true })).toBeVisible();
  await expect(page.getByTestId("track-list-header").getByText("Parts", { exact: true })).toHaveCount(0);
  await expect(page.getByTestId("provenance-lines-key")).toHaveCount(1);
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 900 });
    await expect(visibleStrips(first)).toHaveCount(1);
    const strip = (await visibleStrips(first).boundingBox())!;
    expect(strip.y, `under the creator at ${width}`).toBeGreaterThanOrEqual(await creatorTextBottom(first));
    expect(Math.round((await first.boundingBox())!.height), `row height at ${width}`).toBe(92);
    expect(await overflow(page)).toBeLessThanOrEqual(0);
  }
});

test("forced colours: the lines take the system text colour, and weight and shape still tell AI from a person", async ({ page }) => {
  await linedMocks(page);
  await page.emulateMedia({ forcedColors: "active" });
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const strip = visibleStrips(rows(page).first());
  await expect(strip).toHaveCount(1);
  const found = await strip.evaluate((svg) => {
    const ink = getComputedStyle(svg).color;
    const of = (kind: string) => Array.from(svg.querySelectorAll(`path[data-kind="${kind}"]`)) as SVGPathElement[];
    return {
      ink,
      ai: of("ai").map((p) => ({ stroke: getComputedStyle(p).stroke, width: Number(p.getAttribute("stroke-width")), curved: p.getAttribute("d")!.includes("Q") })),
      person: of("person").map((p) => ({ stroke: getComputedStyle(p).stroke, width: Number(p.getAttribute("stroke-width")), curved: p.getAttribute("d")!.includes("Q") })),
    };
  });
  for (const s of [...found.ai, ...found.person]) expect(s.stroke, "stroke is the forced text colour").toBe(found.ink);
  expect(Math.min(...found.person.map((p) => p.width))).toBeGreaterThan(Math.max(...found.ai.map((p) => p.width)));
  expect(found.ai.every((p) => !p.curved), "AI lines are straight").toBe(true);
  expect(found.person.every((p) => p.curved), "person lines are hand-drawn").toBe(true);
});

test("Discover and a chart with the lines pass axe at 1280 and 390", async ({ page }) => {
  await linedMocks(page);
  for (const path of ["/discover", "/charts/top-100"]) {
    for (const width of [1280, 390]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      await expect(page.getByRole("link", { name: LINED[0].title, exact: true })).toBeVisible();
      const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
      expect(results.violations, `${path} at ${width}`).toEqual([]);
    }
  }
});

// D62 (WCAG 2.5.8, AA): 24 by 24 px, or enough space around. axe runs this rule only when asked. The creator link was the
// one target that failed (16 px high).
test("every target on Discover, a chart and a genre page is at least 24 px, at 1280 and 390", async ({ page }) => {
  await linedMocks(page);
  await page.route("**/api/v1/genres/ambient", (r) => r.fulfill(json({ ...GENRE, tracks: LINED.slice(0, 6) })));
  for (const path of ["/discover", "/charts/top-100", "/genre/ambient"]) {
    for (const width of [1280, 390]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      await expect(page.getByRole("link", { name: LINED[0].title, exact: true })).toBeVisible();
      const results = await new AxeBuilder({ page }).withRules(["target-size"]).analyze();
      expect(results.violations.flatMap((v) => v.nodes.map((n) => n.target.join(" "))), `${path} at ${width}`).toEqual([]);
      expect(results.passes.length, "the rule ran").toBeGreaterThan(0);
    }
  }
});

// D62 (WCAG 1.4.13): the provenance button's name, shown under its icon on hover and on keyboard focus.
const nameLabel = (page: Page) => page.getByTestId("row-provenance-name");
const madeButton = (page: Page, i: number) => page.getByRole("button", { name: `How ${LINED[i].title} was made`, exact: true });

test("the provenance button's name shows on hover, stays while the pointer is on it, and goes on Escape or on leaving", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  for (const path of ["/discover", "/charts/top-100"]) {
    await page.goto(path);
    await expect(madeButton(page, 0)).toBeVisible();
    await expect(nameLabel(page)).toHaveCount(0);
    await madeButton(page, 0).hover();
    await expect(nameLabel(page)).toBeVisible();
    await expect(nameLabel(page)).toHaveText(`How ${LINED[0].title} was made`);
    // Hoverable: the pointer crosses from the button to the label without a gap, and the label is what it is on.
    const box = (await nameLabel(page).boundingBox())!;
    await page.mouse.move(box.x + 12, box.y + box.height - 4, { steps: 12 });
    await expect(nameLabel(page)).toBeVisible();
    expect(await page.evaluate(([x, y]) => document.elementFromPoint(x, y)?.getAttribute("data-testid"), [box.x + 12, box.y + box.height - 4]),
      "nothing in the next row covers the label").toBe("row-provenance-name");
    const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
    expect(results.violations, `${path} with the label shown`).toEqual([]);
    await page.keyboard.press("Escape");
    await expect(nameLabel(page)).toHaveCount(0);
    await page.mouse.move(2, 2);
    await madeButton(page, 1).hover();
    await expect(nameLabel(page)).toHaveText(`How ${LINED[1].title} was made`);
    await page.mouse.move(2, 2);
    await expect(nameLabel(page)).toHaveCount(0);
  }
});

test("the provenance button's name shows on keyboard focus, and not while the panel is open", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await expect(madeButton(page, 0)).toBeVisible();
  // From the control after it, back with the keyboard: a real :focus-visible.
  await rows(page).first().getByRole("link", { name: LINED[0].title, exact: true }).focus();
  await page.keyboard.press("Shift+Tab");
  await expect(madeButton(page, 0)).toBeFocused();
  await expect(nameLabel(page)).toBeVisible();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("group", { name: "How this track was made" })).toBeVisible();
  await expect(nameLabel(page)).toHaveCount(0);
});

test("the provenance button's name fits the screen at 320 and in the home page's columns, and touch never shows it", async ({ page, browser }) => {
  await linedMocks(page);
  await page.route("**/api/v1/charts/*", (r) => r.fulfill(json(LINED_CHART)));
  await page.setViewportSize({ width: 320, height: 800 });
  for (const path of ["/discover", "/charts/top-100", "/genre/ambient"]) {
    await page.goto(path);
    await madeButton(page, 0).hover();
    await expect(nameLabel(page)).toBeVisible();
    const box = (await nameLabel(page).boundingBox())!;
    expect(box.x, `inside the screen on ${path}`).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width, `inside the screen on ${path}`).toBeLessThanOrEqual(320);
    expect(await overflow(page), `no sideways scroll on ${path}`).toBeLessThanOrEqual(0);
  }
  // The place furthest to the right: the home page's second column of rows, just past page-lg. The five lines are the
  // button there (D64).
  await page.setViewportSize({ width: 1100, height: 900 });
  await page.goto("/");
  const buttons = page.getByRole("button", { name: /^How .* was made$/ });
  await expect(buttons.first()).toBeVisible();
  const lefts = await buttons.evaluateAll((els) => els.map((el) => el.getBoundingClientRect().left));
  await buttons.nth(lefts.indexOf(Math.max(...lefts))).hover();
  const last = (await nameLabel(page).boundingBox())!;
  expect(last.x + last.width, "inside the screen on the home page").toBeLessThanOrEqual(1100);
  expect(await overflow(page), "no sideways scroll on the home page").toBeLessThanOrEqual(0);

  const context = await browser.newContext({ hasTouch: true, isMobile: true, viewport: { width: 390, height: 844 }, baseURL: new URL(page.url()).origin });
  const phone = await context.newPage();
  await linedMocks(phone);
  await phone.goto("/discover");
  await madeButton(phone, 0).tap();
  await expect(phone.getByRole("group", { name: "How this track was made" })).toBeVisible();
  await expect(nameLabel(phone)).toHaveCount(0);
  await madeButton(phone, 0).tap();
  await expect(phone.getByRole("group", { name: "How this track was made" })).toHaveCount(0);
  await expect(nameLabel(phone)).toHaveCount(0);
  await context.close();
});

// D59 (PD135): the rendered stroke widths. AI 1 px (on the pixel grid), person 2.4 px. The rendered contrast itself is a
// session measurement, not a test (anti-aliasing varies across machines); see the D59 run report.
test("Discover at 1280: an AI stroke is 1 px and a person stroke 2.4 px wide", async ({ page }) => {
  await linedMocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const strip = visibleStrips(rows(page).first());
  await expect(strip).toHaveCount(1);
  const widths = await strip.evaluate((svg) => ({
    ai: Array.from(svg.querySelectorAll('path[data-kind="ai"]')).map((p) => getComputedStyle(p).strokeWidth),
    person: Array.from(svg.querySelectorAll('path[data-kind="person"]')).map((p) => getComputedStyle(p).strokeWidth),
  }));
  expect(widths.ai.length).toBeGreaterThan(0);
  expect(widths.person.length).toBeGreaterThan(0);
  expect(new Set(widths.ai)).toEqual(new Set(["1px"]));
  expect(new Set(widths.person)).toEqual(new Set(["2.4px"]));
});

