import { test, expect, type Locator, type Page } from "@playwright/test";
import { genreOptionsOf, mockApiFallback, mockGenreOptions } from "./helpers";

// D55 (PD126): border colour utilities paint. Until D55 an unlayered `* { border-color }` in index.css beat every
// Tailwind utility (they live in a cascade layer), so border-primary, border-destructive, ... never showed. The rule is
// now in `@layer base`: still every element's default, and a utility on the element overrides it. Runs in both
// projects (light and dark): the tokens differ, the rule doesn't.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });

async function discoverMocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [], page: 1, pageSize: 20, totalCount: 0 })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

/** The computed colour of `var(--color-<token>)` where `el` sits (a probe beside it, so scoped tokens resolve too). */
function tokenColour(el: Locator, token: string): Promise<string> {
  return el.evaluate((node, t) => {
    const probe = document.createElement("span");
    probe.style.cssText = `position:absolute;border:1px solid var(--color-${t})`;
    (node.parentElement ?? document.body).appendChild(probe);
    const colour = getComputedStyle(probe).borderTopColor;
    probe.remove();
    return colour;
  }, token);
}

const borderColour = (el: Locator) => el.evaluate((node) => getComputedStyle(node).borderTopColor);
const classes = (el: Locator) => el.evaluate((node) => node.getAttribute("class") ?? "");

test("Discover with a genre filter: the active trigger paints border-primary, an inactive one keeps --color-border", async ({ page }) => {
  await discoverMocks(page);
  await page.goto("/discover?genre=ambient");
  const active = page.getByRole("combobox", { name: "Genre" });
  const inactive = page.getByRole("combobox", { name: "Vocals" });
  await expect(active).toHaveAttribute("data-active", "true");
  await expect(inactive).not.toHaveAttribute("data-active");

  expect(await classes(active)).toMatch(/(^|\s)border-primary(\s|$)/);
  const primary = await tokenColour(active, "primary");
  const border = await tokenColour(active, "border");
  expect(primary, "the two tokens differ, so the test can tell them apart").not.toBe(border);
  expect(await borderColour(active)).toBe(primary);
  expect(await borderColour(inactive)).toBe(border);
});

test("/login submitted empty: an invalid field's border is the colour its own class names", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.goto("/login");
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  const email = page.getByLabel("Email");
  await expect(email).toHaveAttribute("aria-invalid", "true");
  await expect(page.getByText("Email is required")).toBeVisible();

  // Read the class, don't guess: the unprefixed border-<token> class, or an aria-invalid: one, which applies here.
  const cls = (await classes(email)).split(/\s+/);
  const tokens = cls
    .map((c) => /^(?:aria-invalid:)?border-([a-z]+)$/.exec(c)?.[1])
    .filter((t): t is string => t !== undefined && !["solid", "dashed", "none", "0", "2"].includes(t));
  const named = tokens[tokens.length - 1];
  expect(named, `a border colour class on the field: ${cls.join(" ")}`).toBeDefined();
  expect(await borderColour(email)).toBe(await tokenColour(email, named!));
});

test("an element with a border and no colour class still computes --color-border (the base-layer default)", async ({ page }) => {
  await discoverMocks(page);
  await page.goto("/discover");
  const header = page.getByRole("banner").first();
  await expect(header).toBeVisible();
  const cls = await classes(header);
  expect(cls).toMatch(/(^|\s)border-b(\s|$)/);
  expect(cls, "no border colour class on it").not.toMatch(/(^|\s|:)border-(?!b(\s|$))[a-z]/);
  const colour = await header.evaluate((node) => getComputedStyle(node).borderBottomColor);
  expect(colour).toBe(await tokenColour(header, "border"));
  // Not preflight's currentColor, which is what would show if the default rule were lost.
  expect(colour).not.toBe(await header.evaluate((node) => getComputedStyle(node).color));
});
