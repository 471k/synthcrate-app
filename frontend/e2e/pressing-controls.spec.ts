import { test, expect, type Locator, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { ADMIN_TOKEN, LANDING, genreOptionsOf, loginAs, mockApiFallback, mockGenreOptions } from "./helpers";

// D63 phase C (PD161, PD163): raised keys, cut channels and quiet panels, as a real browser paints them. The colours'
// contrast is recomputed from the stylesheet in pressingTheme.test.ts (axe can't read text on a gradient, so it skips
// it); here: a key keeps the size its class names, its focus ring and its press, no glow in admin, and forced colours.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
const GLOW = "rgba(108, 255, 58,";
const RING = "rgb(241, 241, 242)";
const CANVAS = "rgb(19, 19, 20)";

async function mocks(page: Page) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [], page: 1, pageSize: 20, totalCount: 0 })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/platform/genres", (r) => r.fulfill(json([
    { id: "g-house", name: "House", slug: "house", parentGenreId: null, isActive: true, trackCount: 0, visibleTrackCount: 0 },
  ])));
}
async function openLogin(page: Page): Promise<Locator> {
  await mocks(page);
  await page.goto("/login");
  const signIn = page.getByRole("button", { name: "Sign in", exact: true });
  await expect(signIn).toBeVisible();
  return signIn;
}
async function openAdminGenres(page: Page): Promise<Locator> {
  await mocks(page);
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto("/platform/genres");
  const add = page.getByRole("button", { name: "Add genre" });
  await expect(add).toBeVisible();
  await expect(page.getByText("House", { exact: true }).first(), "the rows have loaded").toBeVisible();
  return add;
}
const style = (el: Locator, property: string) => el.evaluate((node, p) => getComputedStyle(node).getPropertyValue(p), property);

/** Every visible key or well on the page: its painted height, and the height its own h-N / min-h-N class names (N × 4 px). */
function controlHeights(page: Page) {
  return page.evaluate(() => [...document.querySelectorAll<HTMLElement>(".key-lit, .key-raised, .key-danger, input.surface-well, button.surface-well")]
    .filter((el) => el.offsetHeight > 0)
    .map((el) => {
      const size = (prefix: string) => Math.max(0, ...[...el.classList].map((c) => new RegExp(`^${prefix}-(\\d+)$`).exec(c)?.[1]).filter(Boolean).map((n) => Number(n) * 4));
      return { name: (el.getAttribute("aria-label") ?? el.textContent ?? el.id).trim().slice(0, 30), height: el.offsetHeight, named: Math.max(size("h"), size("min-h")) };
    }));
}

test("edges and borders add nothing to a control's height: sign-in, Discover and an admin page", async ({ page }) => {
  const check = async (where: string, atLeast: number) => {
    const controls = (await controlHeights(page)).filter((c) => c.named > 0);
    expect(controls.length, `${where}: controls found`).toBeGreaterThanOrEqual(atLeast);
    for (const c of controls) expect(c.height, `${where}: ${c.name}`).toBe(c.named);
  };
  const signIn = await openLogin(page);
  expect((await signIn.boundingBox())!.height, "the size it had before D63").toBe(40);
  await check("sign-in", 3);
  await page.goto("/discover");
  await expect(page.getByRole("combobox", { name: "Genre" })).toBeVisible();
  await check("Discover", 5);
  await openAdminGenres(page);
  await check("admin genres", 3);
});

test("a focused key shows the light ring with a gap in the page's colour, and keeps its raised edge", async ({ page }) => {
  const signIn = await openLogin(page);
  const atRest = await style(signIn, "box-shadow");
  expect(atRest).toContain("rgb(29, 99, 16) 0px 3px 0px 0px"); // the edge, #1D6310
  expect(atRest).toContain(GLOW);
  expect(atRest).not.toContain(RING);

  await page.getByLabel("Password", { exact: true }).focus();
  while (!(await signIn.evaluate((el) => el === document.activeElement))) await page.keyboard.press("Tab");
  await expect.poll(() => style(signIn, "box-shadow")).toContain(`${RING} 0px 0px 0px 4px`);
  const focused = await style(signIn, "box-shadow");
  expect(focused, "the gap").toContain(`${CANVAS} 0px 0px 0px 2px`);
  expect(focused, "the edge stays").toContain("rgb(29, 99, 16) 0px 3px 0px 0px");
  // Painted first means on top: gap, then ring, then the edge and the glow.
  expect(focused.indexOf(CANVAS)).toBeLessThan(focused.indexOf(RING));
  expect(focused.indexOf(RING)).toBeLessThan(focused.indexOf("rgb(29, 99, 16)"));
});

test("pressing moves a key 2px and shortens its edge; nothing moves under prefers-reduced-motion", async ({ page }) => {
  const signIn = await openLogin(page);
  const press = async () => {
    await signIn.hover();
    await page.mouse.down();
  };
  // Released away from the button, so nothing is submitted.
  const release = async () => {
    await page.mouse.move(2, 2);
    await page.mouse.up();
  };
  expect(await style(signIn, "transition-duration")).toBe("0.08s");
  await press();
  await expect.poll(() => style(signIn, "translate")).toBe("0px 2px");
  await expect.poll(() => style(signIn, "box-shadow")).toContain("rgb(29, 99, 16) 0px 1px 0px 0px");
  await release();
  await expect.poll(() => style(signIn, "box-shadow")).toContain("rgb(29, 99, 16) 0px 3px 0px 0px");

  await page.emulateMedia({ reducedMotion: "reduce" });
  await press();
  await expect.poll(() => style(signIn, "box-shadow"), "it is pressed").toContain("rgb(29, 99, 16) 0px 1px 0px 0px");
  expect(["none", "0px"]).toContain(await style(signIn, "translate"));
  expect(await style(signIn, "transition-property")).toBe("none");
  await release();
});

test("the admin area has no glow, in a dialog either (PD163)", async ({ page }) => {
  const add = await openAdminGenres(page);
  expect(await style(add, "box-shadow"), "still a green key with an edge").toContain("rgb(29, 99, 16) 0px 3px 0px 0px");
  expect(await style(add, "box-shadow")).not.toContain(GLOW);
  await add.click();
  const dialog = page.getByRole("dialog", { name: "Add genre" });
  await expect(dialog).toBeVisible();
  const save = dialog.getByRole("button", { name: "Add", exact: true });
  expect(await save.evaluate((el) => Boolean(el.closest('[data-area="admin"]'))), "the dialog is outside the admin root").toBe(false);
  expect(await style(save, "box-shadow")).toContain("rgb(29, 99, 16) 0px 3px 0px 0px");
  expect(await style(save, "box-shadow")).not.toContain(GLOW);
});

test("in forced colours, where gradients and shadows are dropped, every key and field still has a border and a focus outline", async ({ page }) => {
  await page.emulateMedia({ forcedColors: "active" });
  const signIn = await openLogin(page);
  expect(await page.evaluate(() => matchMedia("(forced-colors: active)").matches)).toBe(true);
  expect(await style(signIn, "background-image")).toBe("none");
  for (const el of [signIn, page.getByLabel("Email"), page.getByLabel("Password", { exact: true })]) {
    expect(await style(el, "border-top-style")).toBe("solid");
    expect(parseFloat(await style(el, "border-top-width"))).toBeGreaterThanOrEqual(1);
  }
  expect((await signIn.boundingBox())!.height).toBe(40);
  await page.getByLabel("Email").focus();
  expect(await style(page.getByLabel("Email"), "outline-style")).toBe("solid");
  expect(parseFloat(await style(page.getByLabel("Email"), "outline-width"))).toBeGreaterThanOrEqual(2);
});

test("a form with errors passes axe", async ({ page }) => {
  const signIn = await openLogin(page);
  await signIn.click();
  await expect(page.getByText("Email is required")).toBeVisible();
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.nodes.length}`)).toEqual([]);
});
