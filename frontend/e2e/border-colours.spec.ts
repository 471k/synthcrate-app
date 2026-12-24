import { test, expect, type Locator, type Page } from "@playwright/test";
import {
  ARTIST_ID, CREATOR_TOKEN, LANDING, artistFixture, genreOptionsOf, loginAs, mockApiFallback, mockGenreOptions,
} from "./helpers";

// D55 (PD126): border colour utilities paint. Until D55 an unlayered `* { border-color }` in index.css beat every
// Tailwind utility (they live in a cascade layer), so border-primary, border-destructive, ... never showed. The rule is
// now in `@layer base`: still every element's default, and a utility on the element overrides it.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });

async function discoverMocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [], page: 1, pageSize: 20, totalCount: 0 })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Ambient", slug: "ambient" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}

/** The computed colour of `var(--color-<token>)` where `el` sits (a probe beside it). */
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

// D56 (PD127): an invalid field (aria-invalid="true") paints --color-destructive-text, the red made for text on the
// page (3:1 or more as a boundary in every scheme and scope); a valid field beside it keeps --color-border.
async function expectInvalid(field: Locator) {
  await expect(field).toHaveAttribute("aria-invalid", "true");
  const red = await tokenColour(field, "destructive-text");
  expect(red, "the two tokens differ, so the test can tell them apart").not.toBe(await tokenColour(field, "border"));
  await expect.poll(() => borderColour(field)).toBe(red);
}
async function expectValid(field: Locator) {
  await expect(field).not.toHaveAttribute("aria-invalid", "true");
  await expect.poll(() => borderColour(field)).toBe(await tokenColour(field, "border"));
}

test("/login submitted empty: invalid fields paint --color-destructive-text; a field made valid goes back to --color-border", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.goto("/login");
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(page.getByText("Email is required")).toBeVisible();
  const email = page.getByLabel("Email");
  const password = page.getByLabel("Password", { exact: true });
  await expectInvalid(email);
  await expectInvalid(password);

  await email.fill("lena@example.com");
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await expectValid(email);
  await expectInvalid(password);
});

test("the sign-up page submitted with a name only: the empty fields are red, the filled one isn't", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.goto("/register");
  await page.locator("#firstName").fill("Dee");
  await page.getByRole("button", { name: "Create account", exact: true }).click();
  await expectInvalid(page.locator("#email"));
  await expectInvalid(page.locator("#password"));
  await expectValid(page.locator("#firstName"));
});

test("FeedbackDialog submitted empty: title and description are red, the Type select isn't", async ({ page }) => {
  const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (r) => r.fulfill(json(artistFixture())));
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artistFixture())));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.getByRole("button", { name: "Send feedback", exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "Send Feedback" });
  await dialog.getByRole("button", { name: "Send Feedback", exact: true }).click();
  await expect(dialog.getByText("Title is required")).toBeVisible();
  await expectInvalid(dialog.getByLabel("Title"));
  await expectInvalid(dialog.getByLabel("Description"));
  await expectValid(dialog.getByRole("combobox", { name: "Type" }));
});

test("an element with a border and no colour class still computes --color-border (the base-layer default)", async ({ page }) => {
  await discoverMocks(page);
  await page.goto("/discover");
  await expect(page.getByRole("banner").first()).toBeVisible();
  // An element of the test's own: the header stood here until D64 gave it a colour class, and any other could get one too.
  await page.evaluate(() => {
    const box = document.createElement("div");
    box.id = "plain-border";
    box.className = "border-b";
    document.querySelector("main")!.append(box);
  });
  const box = page.locator("#plain-border");
  const colour = await box.evaluate((node) => getComputedStyle(node).borderBottomColor);
  expect(colour).toBe(await tokenColour(box, "border"));
  // Not preflight's currentColor, which is what would show if the default rule were lost.
  expect(colour).not.toBe(await box.evaluate((node) => getComputedStyle(node).color));
});
