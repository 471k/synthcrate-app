import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// Discover's filter row and Sort. D37 (AI1-AI5) added the fourth filter, called "AI involvement", then "AI label"
// (PD63), and "AI use" since D48 (PD91). D48 (PD88, DA3) moved Sort out of the row: from page-lg (1100) the four filters
// share one row and Sort sits in the list's header row, right-aligned: beside the count when unfiltered and, since D49
// (PD97, DB1), beside "Title" when a filter is set, so it no longer moves when the visitor filters. Between page-md and
// page-lg the grid wraps to two lines (Sort in the second); below page-md the Filters sheet holds all five, the filter
// with its full hint. The density and edge-alignment tests are in public-page-breakpoints.spec.ts.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACKS = Array.from({ length: 20 }, (_, i) => ({
  id: `t-${i}`, title: `Long Form Piece Number ${i}`, slug: `long-form-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  generatorName: "Suno", coverUrl: null, durationMs: 200000 + i * 1000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Ambient",
  genreSlug: "ambient", vocalsMode: i % 2 === 0 ? "SyntheticVocals" : "Instrumental", aiClassification: i % 3 === 0 ? "AiAssisted" : "FullyAi",
}));
// D53 (L5) added the fifth filter, Released.
const FILTERS = ["Genre", "Made with", "Vocals", "AI use", "Released"];
const ALL_SIX = [...FILTERS, "Sort"];

let lastQuery = "";
async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => {
    lastQuery = new URL(r.request().url()).search;
    return r.fulfill(json({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: TRACKS.length }));
  });
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

const overflow = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const top = async (page: Page, name: string) => Math.round((await page.getByRole("combobox", { name }).boundingBox())?.y ?? -1);
const ready = (page: Page) => expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();

test("at 1100, 1280 and 1920 the five filters share one row, and Sort sits in the list's header row beside the count", async ({ page }) => {
  await mocks(page);
  for (const width of [1100, 1280, 1920]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await ready(page);
    const tops = await Promise.all(FILTERS.map((name) => top(page, name)));
    expect(new Set(tops).size, `one row of five at ${width}`).toBe(1);
    await expect(page.getByRole("combobox", { name: "AI use" })).toHaveAccessibleDescription("From the creator's declaration.");

    // One Sort on the page (the grid's copy is hidden here), and it is the list header's.
    const sort = page.getByRole("combobox", { name: "Sort" });
    await expect(sort, `one Sort at ${width}`).toHaveCount(1);
    await expect(sort).toHaveAttribute("id", "discover-sort");
    await expect(page.getByRole("group", { name: "Filters" }).getByRole("combobox")).toHaveCount(5);
    const header = page.getByTestId("track-list-header");
    await expect(header.getByRole("combobox", { name: "Sort" })).toBeVisible();
    await expect(header.locator("label", { hasText: "Sort" })).toBeVisible();

    const box = (await sort.boundingBox())!;
    const headerBox = (await header.boundingBox())!;
    const count = (await header.getByText("20 tracks", { exact: true }).boundingBox())!;
    // D58: the first column is Parts now (the five lines), so the columns begin there.
    const genre = (await header.getByText("Parts", { exact: true }).boundingBox())!;
    expect(box.height, `a 44 px Sort at ${width}`).toBeGreaterThanOrEqual(44);
    expect(box.y, "inside the header row").toBeGreaterThanOrEqual(headerBox.y);
    expect(box.y + box.height, "inside the header row").toBeLessThanOrEqual(headerBox.y + headerBox.height);
    expect(count.x + count.width, "the count comes first").toBeLessThan(box.x);
    // Right-aligned in the first cell: it ends where the columns begin (the row's 12 px gap).
    expect(genre.x - (box.x + box.width), `Sort ends at the columns at ${width}`).toBeGreaterThanOrEqual(0);
    expect(genre.x - (box.x + box.width), `Sort ends at the columns at ${width}`).toBeLessThanOrEqual(13);
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

// D62: two filters have a hint. In the row it is for screen readers only, so the five are one height; the sheet shows it.
test("at 1280 the five filters share one top and one bottom edge, their hints unseen; at 390 the Filters sheet shows them", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const boxes = await Promise.all(FILTERS.map(async (name) => (await page.getByRole("combobox", { name }).boundingBox())!));
  expect(new Set(boxes.map((b) => b.y)).size, "one top edge").toBe(1);
  expect(new Set(boxes.map((b) => b.y + b.height)).size, "one bottom edge").toBe(1);
  const row = page.getByRole("group", { name: "Filters" });
  expect((await row.boundingBox())!.height, "nothing hangs below the triggers").toBe(boxes[0].height);
  for (const hint of ["The AI tool the creator used.", "From the creator's declaration."]) {
    expect((await row.getByText(hint, { exact: true }).boundingBox())!.width, `"${hint}" is not seen`).toBeLessThanOrEqual(1);
  }

  await page.setViewportSize({ width: 390, height: 900 });
  await page.getByRole("button", { name: "Filters" }).click();
  const sheet = page.getByRole("dialog", { name: "Filter tracks" });
  for (const hint of [/^The AI tool the creator used\.$/, /^From the creator's declaration: /]) {
    await expect(sheet.getByText(hint)).toBeVisible();
    expect((await sheet.getByText(hint).boundingBox())!.width, `${hint} is seen in the sheet`).toBeGreaterThan(100);
  }
});

// DA4: the column labels keep their distance from the filter row (15 px from its hints before D48).
test("at 1280 and 1920 the column labels sit at least 24 px below the filter row, with and without a filter", async ({ page }) => {
  await mocks(page);
  for (const width of [1280, 1920]) {
    for (const path of ["/discover", "/discover?genre=ambient"]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      await ready(page);
      const filters = (await page.getByRole("group", { name: "Filters" }).boundingBox())!;
      const label = (await page.getByTestId("track-list-header").getByText("Genre", { exact: true }).boundingBox())!;
      expect(label.y - (filters.y + filters.height), `filter row to column labels at ${width}, ${path}`).toBeGreaterThanOrEqual(24);
    }
  }
});

test("choosing a sort in the list header updates the URL and the request, and Sort stays in the header", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover?page=2");
  await ready(page);
  await page.getByTestId("track-list-header").getByRole("combobox", { name: "Sort" }).click();
  await page.getByRole("option", { name: "Title A–Z" }).click();
  await expect(page).toHaveURL(/\/discover\?sort=title$/);
  await expect.poll(() => lastQuery).toContain("sort=title");
  await expect(page.getByTestId("track-list-header").getByRole("combobox", { name: "Sort" })).toHaveText("Title A–Z");
});

// PD97 (D49): a filter no longer moves Sort. DB1: the filtered header row says "Title", then Sort, right-aligned.
test("with a filter set at 1100 and 1280, Sort stays in the list's header row beside Title, and the filter row is five controls", async ({ page }) => {
  await mocks(page);
  for (const width of [1100, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover?genre=ambient");
    await ready(page);
    const tops = await Promise.all(FILTERS.map((name) => top(page, name)));
    expect(new Set(tops).size, `one row of five at ${width}`).toBe(1);
    await expect(page.getByRole("group", { name: "Filters" }).getByRole("combobox")).toHaveCount(5);
    const sort = page.getByRole("combobox", { name: "Sort" });
    await expect(sort, `one Sort at ${width}`).toHaveCount(1);
    await expect(sort).toHaveAttribute("id", "discover-sort");
    const header = page.getByTestId("track-list-header");
    await expect(header.getByRole("combobox", { name: "Sort" })).toBeVisible();
    const title = header.getByText("Title", { exact: true });
    await expect(title).toBeVisible();
    await expect(header.getByText(/tracks/)).toHaveCount(0);
    await expect(page.getByText("20 tracks match", { exact: true })).toBeVisible();

    const box = (await sort.boundingBox())!;
    const headerBox = (await header.boundingBox())!;
    const titleBox = (await title.boundingBox())!;
    // D58: the first column is Parts now (the five lines), so the columns begin there.
    const genre = (await header.getByText("Parts", { exact: true }).boundingBox())!;
    expect(box.height, `a 44 px Sort at ${width}`).toBeGreaterThanOrEqual(44);
    expect(box.y, "inside the header row").toBeGreaterThanOrEqual(headerBox.y);
    expect(box.y + box.height, "inside the header row").toBeLessThanOrEqual(headerBox.y + headerBox.height);
    expect(titleBox.x + titleBox.width, "Title comes first").toBeLessThan(box.x);
    expect(genre.x - (box.x + box.width), `Sort ends at the columns at ${width}`).toBeGreaterThanOrEqual(0);
    expect(genre.x - (box.x + box.width), `Sort ends at the columns at ${width}`).toBeLessThanOrEqual(13);
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

test("Sort sits at the same place with and without a filter, and choosing one in the filtered header keeps the filter", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const sort = page.getByTestId("track-list-header").getByRole("combobox", { name: "Sort" });
  const before = (await sort.boundingBox())!;
  await page.goto("/discover?genre=ambient&page=2");
  await ready(page);
  const after = (await sort.boundingBox())!;
  expect(Math.round(after.x), "same left edge").toBe(Math.round(before.x));
  expect(Math.round(after.width), "same width").toBe(Math.round(before.width));
  await sort.click();
  await page.getByRole("option", { name: "Oldest first" }).click();
  await expect(page).toHaveURL(/\/discover\?genre=ambient&sort=oldest$/);
  await expect.poll(() => lastQuery).toContain("sort=oldest");
  await expect(sort).toHaveText("Oldest first");
});

test("with a filter set at 1000, Sort is in the grid's second line, as without one", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1000, height: 900 });
  await page.goto("/discover?genre=ambient");
  await ready(page);
  const tops = await Promise.all(ALL_SIX.map((name) => top(page, name)));
  expect(new Set(tops).size).toBe(2);
  await expect(page.getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-grid-sort");
  expect(await overflow(page)).toBeLessThanOrEqual(0);
});

test("at 1000 the row wraps to two lines, Sort in the second, with nothing scrolling sideways", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1000, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const tops = await Promise.all(ALL_SIX.map((name) => top(page, name)));
  expect(new Set(tops).size).toBe(2);
  await expect(page.getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-grid-sort");
  await expect(page.getByTestId("track-list-header")).toBeHidden();
  expect(await overflow(page)).toBeLessThanOrEqual(0);
});

test("at 360 the Filters sheet holds all six, AI use with its full hint, and choosing one filters the list", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/discover");
  await ready(page);
  await page.getByRole("button", { name: "Filters" }).click();
  const sheet = page.getByRole("dialog", { name: "Filter tracks" });
  for (const name of ALL_SIX) await expect(sheet.getByRole("combobox", { name }), name).toBeVisible();
  await expect(sheet.getByRole("combobox")).toHaveCount(6);
  await expect(sheet.getByRole("combobox", { name: "Sort" })).toHaveAttribute("id", "discover-sheet-sort");
  const select = sheet.getByRole("combobox", { name: "AI use" });
  await expect(select).toHaveAccessibleDescription(
    "From the creator's declaration: Fully AI means the music, instruments and any vocals were generated by AI.");
  await select.click();
  await page.getByRole("option", { name: "Fully AI" }).click();
  await expect(page).toHaveURL(/[?&]classification=FullyAi(&|$)/);
  await expect.poll(() => lastQuery).toContain("classification=FullyAi");
  expect(await overflow(page)).toBeLessThanOrEqual(0);
});

test("with AI use set, Discover passes axe, shows the chip and keeps Sort in the list header", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover?classification=AiAssisted");
  await ready(page);
  await expect(page.getByRole("button", { name: "Remove filter AI use: AI-assisted" })).toBeVisible();
  await expect(page.getByTestId("track-list-header").getByRole("combobox", { name: "Sort" })).toBeVisible();
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
});

test("unfiltered at 1280, with Sort in the list header, Discover passes axe", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  await expect(page.getByTestId("track-list-header").getByRole("combobox", { name: "Sort" })).toBeVisible();
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
});

// D53 (L5, DX1): the Released filter, from the URL and from the control, at the three widths that change its layout.
test("Released: choosing Past week filters the list, shows its chip, and passes axe at 800, 1100 and 1280", async ({ page }) => {
  await mocks(page);
  for (const width of [800, 1100, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await ready(page);
    await page.getByRole("combobox", { name: "Released" }).click();
    await page.getByRole("option", { name: "Past week" }).click();
    await expect(page).toHaveURL(/\/discover\?released=7d$/);
    await expect.poll(() => lastQuery).toContain("released=7d");
    await expect(page.getByRole("button", { name: "Remove filter Released: Past week" })).toBeVisible();
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
    const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
    expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
  }
});

// D54 (PD122): the compact filter bar. Each facet's name sits inside its trigger; the label is for screen readers only.
const LONG_GENRE = "Melodic House & Techno and Progressive";

test("the filter bar is one control high at 800, 1100 and 1280, and a long genre name truncates instead of wrapping", async ({ page }) => {
  await mocks(page);
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }, { id: "g2", name: LONG_GENRE, slug: "long" }]));
  for (const width of [800, 1100, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover?genre=long&vocals=SyntheticVocals");
    await ready(page);
    const group = page.getByRole("group", { name: "Filters" });
    await expect(group.getByRole("combobox", { name: "Genre" })).toContainText(LONG_GENRE);
    for (const name of FILTERS) {
      const trigger = group.getByRole("combobox", { name });
      const prefix = trigger.locator("> span").nth(0);
      const value = trigger.locator("> span").nth(1);
      await expect(prefix, `${name} inside its trigger at ${width}`).toHaveText(name);
      expect(Math.round((await trigger.boundingBox())!.height), `${name} is 44 px high at ${width}`).toBe(44);
      expect((await prefix.boundingBox())!.height, `${name}'s prefix is one line at ${width}`).toBeLessThanOrEqual(21);
      expect((await value.boundingBox())!.height, `${name}'s value is one line at ${width}`).toBeLessThanOrEqual(21);
      expect(await prefix.evaluate((el) => el.scrollWidth - el.clientWidth), `${name}'s prefix is whole at ${width}`).toBeLessThanOrEqual(0);
    }
    const long = group.getByRole("combobox", { name: "Genre" }).locator("> span").nth(1);
    expect(await long.evaluate((el) => el.scrollWidth - el.clientWidth), `truncated at ${width}`).toBeGreaterThan(0);
    expect(await overflow(page), `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  }
});

// D54-C1: from 800 to 1099 Sort keeps its label above, lifted into the gap, so its trigger lines up with its row.
test("at 800 Sort's trigger lines up with AI use and Released, and its label overlaps nothing above it", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 800, height: 900 });
  await page.goto("/discover");
  await ready(page);
  expect(await top(page, "Sort")).toBe(await top(page, "AI use"));
  const label = (await page.getByTestId("discover-grid-sort-cell").locator("label").boundingBox())!;
  const vocals = (await page.getByRole("combobox", { name: "Vocals" }).boundingBox())!;
  expect(label.y).toBeGreaterThanOrEqual(vocals.y + vocals.height);
});

test("unfiltered, the compact grid passes axe at 800 and 1280, and the page does at 768, where the sheet takes over", async ({ page }) => {
  await mocks(page);
  for (const width of [768, 800, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await ready(page);
    const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
    expect(results.violations, `at ${width}: ` + results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
  }
});

test("at 390 the Filters sheet keeps its visible labels above the filters", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/discover");
  await ready(page);
  await page.getByRole("button", { name: "Filters" }).click();
  const sheet = page.getByRole("dialog", { name: "Filter tracks" });
  for (const name of ALL_SIX) {
    const trigger = (await sheet.getByRole("combobox", { name }).boundingBox())!;
    const label = (await sheet.locator("label").filter({ hasText: new RegExp(`^${name}$`) }).boundingBox())!;
    expect(label.width, `${name}'s label is visible`).toBeGreaterThan(10);
    expect(label.y + label.height, `${name}'s label sits above its control`).toBeLessThanOrEqual(trigger.y);
  }
});
