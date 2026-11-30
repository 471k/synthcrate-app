import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LANDING, artistFixture, mockApiFallback, loginAs } from "./helpers";

// The creator profile's Social tab in every state that matters: what an admin sees, what the creator sees on their
// own profile, someone else's profile, a failed load, and the disconnect dialog. Each state must be axe-clean
// (WCAG 2.1 AA) in both the light and dark projects, and never a bare "—" with no reason. Instagram (its own sync
// panel) went with the Instagram sync, so the tab lists four platforms.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

const ARTIST = artistFixture();

interface LinkOverrides {
  handle?: string | null;
  isVerified?: boolean;
  isOAuthConfigured?: boolean;
  isManualCheckSupported?: boolean;
}

function links(overrides: Partial<Record<string, LinkOverrides>> = {}) {
  return ["TikTok", "Facebook", "X", "YouTube"].map((platform) => ({
    platform,
    handle: null,
    isVerified: false,
    verifiedAt: null,
    verificationMethod: null,
    isOAuthConfigured: platform === "TikTok",
    isManualCheckSupported: platform !== "TikTok",
    hasPendingCode: false,
    pendingCodeExpiresAt: null,
    ...overrides[platform],
  }));
}

interface Scenario {
  social?: ReturnType<typeof links>;
  linksFail?: boolean;
  /** Which user the creator profile belongs to; defaults to the signed-in creator ("their own profile"). */
  artistUserId?: string;
}

async function mockSocialTab(page: Page, scenario: Scenario = {}) {
  await mockApiFallback(page);
  const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
  const artist = { ...ARTIST, userId: scenario.artistUserId ?? ARTIST.userId };
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (route) => route.fulfill(json(artist)));
  await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(ARTIST)));
  await page.route(`**/api/v1/artists/${ARTIST_ID}/social`, (route) =>
    scenario.linksFail ? route.fulfill(json({ title: "boom" }, 500)) : route.fulfill(json(scenario.social ?? links())));
}

async function openSocialTab(page: Page, role: "admin" | "creator") {
  if (role === "admin") {
    await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  } else {
    await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  }
  await page.goto(`/artists/${ARTIST_ID}?tab=social`);
  await expect(page.getByRole("tab", { name: "Social" })).toHaveAttribute("aria-selected", "true");
}

async function expectAxeClean(page: Page, disabledRules: string[] = []) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).disableRules(disabledRules).analyze();
  const summary = results.violations
    .map((v) => `- [${v.id}] ${v.help} (${v.nodes.length} node${v.nodes.length === 1 ? "" : "s"}): ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)
    .join("\n");
  expect(results.violations, summary).toEqual([]);
}

test.describe("Creator Social tab", () => {
  test("admin, nothing linked: four rows, one action each, axe-clean", async ({ page }) => {
    await mockSocialTab(page);
    await openSocialTab(page, "admin");

    const list = page.getByRole("list", { name: "Connected accounts" });
    await expect(list.getByRole("listitem")).toHaveCount(4);
    await expect(page.getByRole("button", { name: "Connect TikTok" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Get verification code for Facebook" })).toBeVisible();
    await expect(list).not.toContainText("—");
    await expectAxeClean(page);
  });

  test("admin, TikTok verified + Facebook handle added: axe-clean", async ({ page }) => {
    await mockSocialTab(page, {
            social: links({
                TikTok: { handle: "rafa.ink", isVerified: true },
        Facebook: { handle: "rafaink" },
      }),
    });
    await openSocialTab(page, "admin");

    await expect(page.getByText("@rafa.ink")).toBeVisible();
    await expect(page.getByText("Handle added")).toBeVisible();
    await expect(page.getByRole("button", { name: "Disconnect TikTok" })).toBeVisible();
    await expectAxeClean(page);
  });

  test("a platform not configured on the server says so in visible text", async ({ page }) => {
    await mockSocialTab(page, { social: links({ YouTube: { isOAuthConfigured: false, isManualCheckSupported: false } }) });
    await openSocialTab(page, "admin");

    await expect(page.getByText("Not available on this server yet.")).toBeVisible();
    await expect(page.getByText("Unavailable")).toBeVisible();
    await expectAxeClean(page);
  });

  test("creator on their own profile: connects and verifies for themselves, axe-clean", async ({ page }) => {
    await mockSocialTab(page);
    await openSocialTab(page, "creator");

    await expect(
      page.getByText("Link your accounts so people can find you and see a Verified badge on your public profile."),
    ).toBeVisible();
    await expect(page.getByText(/only this creator manages/i)).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Connect TikTok" })).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Facebook handle" })).toBeVisible();
    await expect(page.getByRole("link", { name: /view public profile/i }).first()).toBeVisible();
    await expectAxeClean(page);
  });

  test("creator typing a handle saves it against their own profile", async ({ page }) => {
    await mockSocialTab(page);
    const saved = page.waitForRequest(
      (req) => req.method() === "PUT" && req.url().endsWith(`/api/v1/artists/${ARTIST_ID}/social/Facebook/handle`),
    );
    await page.route(`**/api/v1/artists/${ARTIST_ID}/social/Facebook/handle`, (route) => route.fulfill({ status: 204 }));
    await openSocialTab(page, "creator");

    await page.getByRole("textbox", { name: "Facebook handle" }).fill("rafa.ink");
    await page.getByRole("textbox", { name: "Facebook handle" }).blur();

    expect((await saved).postDataJSON()).toEqual({ handle: "rafa.ink" });
  });

  test("creator viewing someone else's profile: read-only rows and an explanation, axe-clean", async ({ page }) => {
    await mockSocialTab(page, { artistUserId: "someone-else" });
    await openSocialTab(page, "creator");

    await expect(page.getByText("Only this creator manages the connections on their profile.")).toBeVisible();
    const list = page.getByRole("list", { name: "Connected accounts" });
    await expect(list.getByRole("button")).toHaveCount(0);
    await expect(list.getByRole("textbox")).toHaveCount(0);
    await expect(list).not.toContainText("—");
    await expect(page.getByRole("link", { name: /view public profile/i })).toHaveCount(0);
    await expectAxeClean(page);
  });

  test("a failed load shows an alert with Try again, not a false 'Not linked' state, axe-clean", async ({ page }) => {
    await mockSocialTab(page, { linksFail: true });
    await openSocialTab(page, "admin");

    await expect(page.getByRole("alert").filter({ hasText: "couldn't load" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Try again" })).toBeVisible();
    await expect(page.getByText("Not linked")).toHaveCount(0);
    await expectAxeClean(page);
  });

  test("disconnect confirmation is a themed dialog with Cancel focused, axe-clean", async ({ page }) => {
    await mockSocialTab(page, { social: links({ TikTok: { handle: "rafa.ink", isVerified: true } }) });
    await openSocialTab(page, "admin");

    await page.getByRole("button", { name: "Disconnect TikTok" }).click();
    const dialog = page.getByRole("dialog", { name: "Disconnect TikTok?" });
    await expect(dialog).toBeVisible();
    await expect(dialog.getByRole("button", { name: "Cancel" })).toBeFocused();
    await expectAxeClean(page);

    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();
  });

  test("at 375px the rows stack and the page does not scroll sideways", async ({ page }) => {
    await page.setViewportSize({ width: 375, height: 800 });
    await mockSocialTab(page);
    await openSocialTab(page, "admin");

    await expect(page.getByRole("button", { name: "Connect TikTok" })).toBeVisible();
    const sideways = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    expect(sideways).toBeLessThanOrEqual(0);
  });
});
