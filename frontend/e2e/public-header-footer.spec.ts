import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { genreOptionsOf, LANDING, LISTENER_TOKEN, loginAs, mockApiFallback, mockGenreOptions } from "./helpers";

// D48 P3: the public header's row is contained at the page content's width (PD92), the current section has a line
// under it (DA7), Help is linked from the footer and the account menu (DA5), and a listener's menu offers Account in
// place of Dashboard (DA6). The fold and the 44 px header targets stay in public-page-breakpoints.spec.ts.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const TRACKS = Array.from({ length: 6 }, (_, i) => ({
  id: `t-${i}`, title: `Long Form Piece Number ${i}`, slug: `long-form-${i}`, creatorName: "Maria Silva Hoxhaj", creatorSlug: "maria-silva",
  generatorName: "Suno", coverUrl: null, durationMs: 200000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Ambient", genreSlug: "ambient",
  vocalsMode: "Instrumental", aiClassification: "FullyAi",
}));

async function mocks(page: Page) {
  await page.addInitScript(() => { if (window.top === window) localStorage.setItem("cookie-consent", "accepted"); });
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: TRACKS.length })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}
const ready = (page: Page) => expect(page.getByRole("link", { name: "Long Form Piece Number 0" })).toBeVisible();

test("the header's row lines up with the page content at 1280 and 1920, and its background spans the window", async ({ page }) => {
  await mocks(page);
  for (const width of [1280, 1920]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await ready(page);
    const brand = (await page.getByRole("link", { name: "SynthCrate home" }).boundingBox())!;
    const h1 = (await page.getByRole("heading", { level: 1, name: "Discover" }).boundingBox())!;
    expect(Math.abs(brand.x - h1.x), `wordmark and h1 left edges at ${width}`).toBeLessThanOrEqual(1);
    const row = (await page.getByTestId("public-header-row").boundingBox())!;
    const main = (await page.locator("main#main-content").boundingBox())!;
    expect(Math.abs(row.x - main.x), `row and content left edges at ${width}`).toBeLessThanOrEqual(1);
    expect(Math.abs((row.x + row.width) - (main.x + main.width)), `row and content right edges at ${width}`).toBeLessThanOrEqual(1);
    // The last header control ends where the list does.
    const lastLink = (await page.getByRole("navigation", { name: "Site navigation" }).getByRole("link").last().boundingBox())!;
    const list = (await page.getByRole("list", { name: "Tracks" }).boundingBox())!;
    expect(Math.abs((lastLink.x + lastLink.width) - (list.x + list.width)), `right edges at ${width}`).toBeLessThanOrEqual(1);
    const banner = (await page.getByRole("banner", { name: "Site header" }).boundingBox())!;
    expect(Math.round(banner.x)).toBe(0);
    expect(Math.round(banner.width), `full-width background at ${width}`).toBe(await page.evaluate(() => document.documentElement.clientWidth));
    expect(Math.round(banner.height), "the header keeps its height").toBe(57);
  }
});

test("the current section has a 2 px line in the primary colour inside its link, and the other links have none", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const nav = page.getByRole("navigation", { name: "Site navigation" });
  const line = (role: "link" | "button", name: string) => nav.getByRole(role, { name, exact: true }).evaluate((el) => {
    const after = getComputedStyle(el, "::after");
    const link = el.getBoundingClientRect();
    return {
      content: after.content, height: after.height, background: after.backgroundColor, position: after.position,
      bottom: parseFloat(after.bottom), linkHeight: link.height,
    };
  });
  const primary = await page.evaluate(() => {
    const probe = document.createElement("div");
    probe.className = "bg-primary";
    document.body.appendChild(probe);
    const colour = getComputedStyle(probe).backgroundColor;
    probe.remove();
    return colour;
  });
  const current = await line("link", "Discover");
  expect(current.content).toBe('""');
  expect(current.position).toBe("absolute");
  expect(current.height).toBe("2px");
  expect(current.background).toBe(primary);
  expect(current.linkHeight).toBeGreaterThanOrEqual(44);
  expect(current.bottom, "inside the link").toBeGreaterThanOrEqual(0);
  expect((await line("button", "Charts")).content).toBe("none");
});

test("the footer's first link is Help, and it opens the user manual", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const links = page.getByRole("navigation", { name: "Help and policy links" }).getByRole("link");
  await expect(links).toHaveText(["Help", "Privacy Policy", "Terms of Service", "Contact"]);
  await links.first().click();
  await expect(page).toHaveURL(/\/user-manual\/index\.html$/);
  await expect(page.getByRole("heading", { level: 1, name: "SynthCrate User Manual" })).toBeVisible();
});

test("a signed-in listener's account menu offers Account and Help, and passes axe at 1280 and 360", async ({ page }) => {
  await mocks(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await loginAs(page, LISTENER_TOKEN, "lena@example.com", LANDING.listener);
  await page.goto("/discover");
  await ready(page);
  for (const width of [1280, 360]) {
    await page.setViewportSize({ width, height: 800 });
    const button = page.getByRole("button", { name: "Account menu" });
    await button.click();
    const menu = page.getByRole("menu", { name: "Account options" });
    await expect(menu.getByRole("menuitem")).toHaveText(["Account", "Help", "Sign out"]);
    await expect(menu.getByRole("menuitem", { name: "Help" })).toHaveAttribute("href", "/user-manual/index.html");
    const box = (await menu.boundingBox())!;
    expect(box.x, `the menu stays on screen at ${width}`).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width, `the menu stays on screen at ${width}`).toBeLessThanOrEqual(width);
    const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
    expect(results.violations, `at ${width}\n` + results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
    await page.keyboard.press("Escape");
    await expect(menu).toBeHidden();
  }
  await page.getByRole("button", { name: "Account menu" }).click();
  await page.getByRole("menuitem", { name: "Account" }).click();
  await expect(page).toHaveURL(/\/account$/);
  await expect(page.getByRole("heading", { level: 1, name: "Account" })).toBeVisible();
});

// D64 (PD160): Charts is a menu of the three charts.
test("the Charts menu opens from the keyboard, inside the window, passes axe and leads to a chart", async ({ page }) => {
  await mocks(page);
  for (const width of [640, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/discover");
    await ready(page);
    const trigger = page.getByRole("button", { name: "Charts", exact: true });
    await trigger.focus();
    await page.keyboard.press("Enter");
    const menu = page.getByRole("menu");
    await expect(menu.getByRole("menuitem")).toHaveCount(3);
    await expect(menu.getByRole("menuitem", { name: "Top 100" })).toBeFocused();
    const box = (await menu.boundingBox())!;
    expect(box.x, `on screen at ${width}`).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width, `on screen at ${width}`).toBeLessThanOrEqual(width);
    for (const item of await menu.getByRole("menuitem").all()) expect((await item.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    expect((await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze()).violations).toEqual([]);
    await page.keyboard.press("Escape");
    await expect(menu).toHaveCount(0);
    await expect(trigger).toBeFocused();
  }
  await page.keyboard.press("Enter");
  await expect(page.getByRole("menuitem", { name: "Top 100" })).toBeFocused();
  await page.keyboard.press("ArrowDown");
  await expect(page.getByRole("menuitem", { name: "Hype" })).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/\/charts\/hype$/);
  await expect(page.getByRole("button", { name: "Charts", exact: true })).toHaveAttribute("aria-current", "true");
});

// D64 (PD158): the footer sits at the content's width, its links are 32 px tall, and the player bar never covers its end.
test("the grouped footer: content width, 32 px links, two columns on a phone, clear of the player bar", async ({ page }) => {
  await mocks(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TRACKS.map((t) => ({ ...t, hasPreview: true })), page: 1, pageSize: 20, totalCount: 6 })));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await ready(page);
  const footer = page.getByRole("contentinfo", { name: "Site footer" });
  const listen = footer.getByRole("navigation", { name: "Listen" });
  const create = footer.getByRole("navigation", { name: "Create" });
  const help = footer.getByRole("navigation", { name: "Help and policy links" });
  const left = (await footer.getByText("SynthCrate", { exact: true }).boundingBox())!;
  const h1 = (await page.getByRole("heading", { level: 1, name: "Discover" }).boundingBox())!;
  expect(Math.abs(left.x - h1.x), "the footer starts where the page does").toBeLessThanOrEqual(1);
  const top = async (nav: typeof listen) => Math.round((await nav.boundingBox())!.y);
  expect(new Set([await top(listen), await top(create), await top(help)]).size, "one row of groups").toBe(1);
  for (const link of await footer.getByRole("link").all()) expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(32);

  await page.setViewportSize({ width: 390, height: 844 });
  expect(await top(listen)).toBe(await top(create));
  expect(await top(help)).toBeGreaterThan(await top(listen));

  await page.getByRole("button", { name: /^Play Long Form Piece Number 0/ }).click();
  const bar = page.getByRole("region", { name: "Player" });
  await expect(bar).toBeVisible();
  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  const contact = (await help.getByRole("link", { name: "Contact" }).boundingBox())!;
  expect(contact.y + contact.height, "the last link is above the bar").toBeLessThanOrEqual((await bar.boundingBox())!.y);
});
