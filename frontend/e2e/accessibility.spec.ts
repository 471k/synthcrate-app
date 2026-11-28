import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import {
  ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LANDING,
  artistFixture, mockApiFallback, loginAs,
} from "./helpers";

// WCAG 2.1 AA automated coverage (CLAUDE.md rule 6) on the extracted shell's highest-traffic pages: sign-in and both
// sign-ups, Discover, a creator's own profile, and the admin's audit log. CI's "Frontend" job gates on it. The
// template's booking, My Studios, owner dashboard and deposit-payment scans went with those pages (P6, 2026-11-26).

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

function violationSummary(violations: { id: string; help: string; nodes: unknown[] }[]): string {
  if (violations.length === 0) return "";
  return violations
    .map((v) => `- [${v.id}] ${v.help} (${v.nodes.length} node${v.nodes.length === 1 ? "" : "s"})`)
    .join("\n");
}

// A Sonner toast fades/slides in over ~150ms. axe blends a partly transparent element's
// text colour into the background, so a scan that lands mid-animation reads the toast
// (opacity ~0.4 at mount) as low-contrast grey and reports a false color-contrast
// violation — measured: opacity 0.41 at mount, 1.0 (rgb(23,23,23) on white) 150ms later.
// It only surfaced when a runner happened to be fast enough to scan inside that window,
// which is how it flaked on main CI and silently skipped the CD deploy (2026-09-24).
// Waiting for every toast to be fully opaque (or gone) makes the scan deterministic while
// still checking the toast's real, settled contrast. Resolves immediately when none exist.
async function waitForToastsToSettle(page: Page) {
  await page.waitForFunction(() =>
    Array.from(document.querySelectorAll("[data-sonner-toast]")).every(
      (el) => getComputedStyle(el).opacity === "1",
    ),
  );
}

async function assertNoViolations(builder: AxeBuilder, page: Page) {
  await waitForToastsToSettle(page);
  const results = await builder.withTags(WCAG_TAGS).analyze();
  expect(results.violations, violationSummary(results.violations)).toEqual([]);
}

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=", "base64");
const IMAGE = { imageId: "img-1", imageUrl: "https://cdn.example.com/p1.jpg", style: null, category: null };

/** The signed-in creator on their own profile, with one portfolio image (so the category picker renders). */
async function openOwnProfile(page: Page, tab = "") {
  await mockApiFallback(page);
  await page.route("https://cdn.example.com/**", (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
  const artist = artistFixture({ portfolioImages: [IMAGE] });
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (route) => route.fulfill(json(artist)));
  await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(artist)));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto(`/artists/${ARTIST_ID}${tab}`);
  await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
}

test.describe("Accessibility (WCAG 2.1 AA) — critical surfaces", () => {

  for (const [name, path] of [
    ["sign-in", "/login"],
    ["listener sign-up", "/register"],
    ["creator sign-up", "/creator-register"],
  ] as const) {
    test(`${name} page has no violations`, async ({ page }) => {
      await mockApiFallback(page);
      await page.goto(path);
      await expect(page.getByRole("button", { name: /sign in|create/i }).first()).toBeVisible();
      await assertNoViolations(new AxeBuilder({ page }), page);
    });
  }

  test("Discover with a feed has no violations", async ({ page }) => {
    await mockApiFallback(page);
    await page.route("https://cdn.example.com/**", (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
    await page.route("**/api/v1/public/portfolio/feed*", (route) => route.fulfill(json([
      { ...IMAGE, artistName: "Maria Silva", artistSlug: "maria-silva", averageRating: 4.5, reviewCount: 8,
        imageAverageRating: null, imageReviewCount: 0, viewCount: 40 },
    ])));
    await page.goto("/discover");
    await expect(page.getByLabel(/Maria Silva/).first()).toBeVisible();
    await assertNoViolations(new AxeBuilder({ page }), page);
  });

  test("a creator's own profile, on each tab, has no violations", async ({ page }) => {
    await openOwnProfile(page);
    await assertNoViolations(new AxeBuilder({ page }), page);
    for (const name of ["Portfolio", "Social"]) {
      await page.getByRole("tab", { name }).click();
      await expect(page.getByRole("tab", { name })).toHaveAttribute("aria-selected", "true");
      await assertNoViolations(new AxeBuilder({ page }), page);
    }
  });

  test("the admin audit log has no violations", async ({ page }) => {
    await mockApiFallback(page);
    await page.route(/\/api\/v1\/platform\/audit-log(\?|$)/, (route) => route.fulfill(json({
      items: [{
        id: "log-1", actorUserId: "u-admin", actorRole: "admin", action: "ConductReport.StatusUpdated",
        targetType: "ConductReport", targetId: "11111111-1111-1111-1111-111111111111",
        metadata: null, createdAt: "2026-11-20T10:00:00Z",
      }],
      totalCount: 1, page: 1, pageSize: 50,
    })));
    await page.route("**/api/v1/platform/audit-log/vocabulary", (route) => route.fulfill(json({
      actions: ["ConductReport.StatusUpdated"], targetTypes: ["ConductReport"],
    })));
    await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
    await page.goto("/platform/audit-log");
    await expect(page.getByRole("cell", { name: "ConductReport.StatusUpdated" }).first()).toBeVisible();
    await assertNoViolations(new AxeBuilder({ page }), page);
  });

});

// ── After Hours scoped palette ────────────────────────────────────────────────────────
// The signed-in scans above already cover themed screens (each sits inside a role layout carrying
// data-theme="after-hours"), in both colour-scheme projects. These tests make that coverage non-vacuous: they assert
// the scoped palette is what actually rendered — on the screen AND on overlays Radix portals to <body>, outside the
// layout — and scan with those overlays open; and that public pages still render the unscoped palette.

const AFTER_HOURS = {
  light: { canvas: "rgb(245, 241, 232)", surface: "rgb(255, 253, 247)" },
  dark:  { canvas: "rgb(25, 22, 29)",    surface: "rgb(33, 29, 38)" },
} as const;
// index.css's unscoped --color-background: hsl(0 0% 100%) / hsl(240 10% 3.9%).
const UNSCOPED_BACKGROUND = { light: "rgb(255, 255, 255)", dark: "rgb(9, 9, 11)" } as const;
// A toast paints --color-popover / --color-popover-foreground / --color-border (index.css).
// Unscoped: hsl(0 0% 100%) / hsl(240 10% 3.9%) / hsl(240 5.9% 58%) light,
//           hsl(240 10% 3.9%) / hsl(0 0% 98%) / hsl(240 5% 40%) dark.
const UNSCOPED_TOAST = {
  light: { bg: "rgb(255, 255, 255)", color: "rgb(9, 9, 11)",    border: "rgb(142, 142, 154)" },
  dark:  { bg: "rgb(9, 9, 11)",      color: "rgb(250, 250, 250)", border: "rgb(97, 97, 107)" },
} as const;
// After Hours: #FFFDF7 / #19161D / #80718D light, #211D26 / #F5F1E8 / #877A93 dark.
const AFTER_HOURS_TOAST = {
  light: { bg: AFTER_HOURS.light.surface, color: "rgb(25, 22, 29)",    border: "rgb(128, 113, 141)" },
  dark:  { bg: AFTER_HOURS.dark.surface,  color: "rgb(245, 241, 232)", border: "rgb(135, 122, 147)" },
} as const;

async function colourScheme(page: Page): Promise<"light" | "dark"> {
  return page.evaluate(() => (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light"));
}

/** The background colour actually painted behind `selector`'s first match: its own, or the
 *  nearest ancestor's that isn't transparent. */
async function paintedBackground(page: Page, selector: string): Promise<string> {
  return page.evaluate((sel) => {
    let el = document.querySelector(sel);
    while (el) {
      const bg = getComputedStyle(el).backgroundColor;
      if (bg !== "rgba(0, 0, 0, 0)" && bg !== "transparent") return bg;
      el = el.parentElement;
    }
    return "none";
  }, selector);
}

test.describe("After Hours palette — scoped to authenticated layouts", () => {

  test("themed screen and its portalled overlays (select, help sheet) render the scoped palette and pass axe", async ({ page }) => {
    await openOwnProfile(page, "?tab=portfolio");
    const mode = await colourScheme(page);
    const palette = AFTER_HOURS[mode];

    // The layout root carries the scope and paints the After Hours canvas…
    await expect(page.locator('[data-theme="after-hours"]')).toHaveCount(1);
    expect(await paintedBackground(page, '[data-theme="after-hours"]')).toBe(palette.canvas);
    // …while <html>/<body> themselves stay unscoped (no global theme).
    expect(await page.evaluate(() => document.documentElement.hasAttribute("data-theme"))).toBe(false);
    expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe(UNSCOPED_BACKGROUND[mode]);

    // Select: Radix portals the listbox to <body>, outside the layout div.
    await page.getByRole("combobox", { name: "Portfolio category" }).click();
    await page.getByRole("listbox").waitFor({ state: "visible", timeout: 5_000 });
    // (Proves the premise: the listbox is NOT inside the themed subtree.)
    expect(await page.evaluate(() => Boolean(document.querySelector('[role="listbox"]')?.closest("[data-theme]")))).toBe(false);
    expect(await paintedBackground(page, '[role="listbox"]')).toBe(palette.surface);
    // Scanned on the overlay itself: with a Radix modal open, the rest of the page is aria-hidden on purpose.
    await assertNoViolations(new AxeBuilder({ page }).include('[role="listbox"]'), page);
    await page.keyboard.press("Escape");
    await expect(page.getByRole("listbox")).toHaveCount(0);

    // Help sheet: a Radix Dialog, also portalled to <body>.
    await page.getByRole("button", { name: "Open help menu" }).click();
    const sheet = page.getByRole("dialog", { name: "Help" });
    await expect(sheet).toBeVisible();
    // Let the slide-in finish so axe reads settled colours, not a mid-animation frame.
    await expect.poll(() => sheet.evaluate((el) => el.getAnimations().length)).toBe(0);
    expect(await paintedBackground(page, '[role="dialog"]')).toBe(palette.canvas);
    await assertNoViolations(new AxeBuilder({ page }).include('[role="dialog"]'), page);
  });

  // Sonner's stylesheet is unlayered, so it beats every Tailwind utility; index.css themes toasts through Sonner's own
  // --normal-* variables instead. These assert the painted colours of a REAL toast — one out of scope (sign-up) and
  // one in scope (a failed profile save) — in whichever colour scheme this project runs, and scan each with axe.
  test("toasts paint the app palette out of scope and the After Hours palette in scope, and pass axe", async ({ page }) => {
    const settledToast = async (text: RegExp) => {
      const toast = page.locator("[data-sonner-toast]").filter({ hasText: text }).first();
      await expect(toast).toBeVisible({ timeout: 10_000 });
      await waitForToastsToSettle(page);
      return toast.evaluate((el) => {
        const s = getComputedStyle(el);
        return { bg: s.backgroundColor, color: s.color, border: s.borderTopColor, themed: Boolean(el.closest("[data-theme]")) };
      });
    };

    // ── Out of scope: the public sign-up page (no data-theme). The account is created but the automatic sign-in is
    // refused, which raises a real toast. (The template used the contact form; with no contact address set, E4, the
    // contact page has none.) ──
    await mockApiFallback(page);
    await page.route("**/api/v1/auth/login", (route) => route.fulfill(json({ title: "Unauthorized" }, 401)));
    await page.goto("/register");
    const mode = await colourScheme(page);
    await page.getByLabel("First name").fill("Lena");
    await page.getByLabel("Email").fill("lena@example.com");
    await page.getByLabel("Password", { exact: true }).fill("Password123!");
    await page.getByLabel("Confirm password", { exact: true }).fill("Password123!");
    await page.getByRole("button", { name: "Create account" }).click();
    const outside = await settledToast(/Account created/);
    expect(await page.locator("[data-theme]").count()).toBe(0);
    expect(outside).toEqual({ ...UNSCOPED_TOAST[mode], themed: false });
    await assertNoViolations(new AxeBuilder({ page }).include("[data-sonner-toaster]"), page);

    // ── In scope: a profile save the mocked API rejects fires a real toast.error. ──
    await page.unrouteAll({ behavior: "ignoreErrors" });
    await openOwnProfile(page);
    await page.route(`**/api/v1/artists/${ARTIST_ID}`, async (route) => {
      if (route.request().method() === "PUT") {
        await route.fulfill(json({ title: "Bad Request", detail: "That address is taken." }, 400));
      } else {
        await route.fallback();
      }
    });
    await page.getByRole("button", { name: "Edit" }).click();
    await page.getByRole("button", { name: /save changes/i }).click();
    const inside = await settledToast(/./);
    // The toaster mounts beside the router, NOT inside the themed layout — the scoped
    // colours reach it only through index.css's `body:has(...) [data-sonner-toaster]` hook.
    expect(inside).toEqual({ ...AFTER_HOURS_TOAST[mode], themed: false });
    await assertNoViolations(new AxeBuilder({ page }).include("[data-sonner-toaster]"), page);
  });

  test("public pages outside the four layouts keep the unscoped palette", async ({ page }) => {
    await mockApiFallback(page);
    const mode = await (async () => { await page.goto("/login"); return colourScheme(page); })();
    for (const path of ["/login", "/features", "/discover"]) {
      await page.goto(path);
      await page.waitForLoadState("networkidle");
      await expect(page.locator("[data-theme]"), path).toHaveCount(0);
      expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor), path).toBe(UNSCOPED_BACKGROUND[mode]);
      expect(
        await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--color-background").trim()),
        path,
      ).not.toBe(mode === "light" ? "#f5f1e8" : "#19161d");
    }
  });

});

// ── After Hours on the public catalog (UX1, 2026-11-28) ─────────────────────────────────
// PublicCatalogLayout carries the scope on the public catalog route families. Each page below is mocked to a loaded
// state, then checked for exactly one scope, the After Hours canvas, an unscoped <html>, and a clean axe scan.

const catalogTrack = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
});
const CATALOG_CHART = {
  chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23", periodEnd: "2026-11-29", version: 3,
  computedAt: "2026-11-25T03:15:00Z", nextCursor: null,
  entries: [
    { rank: 1, previousRank: 4, track: catalogTrack("t1", "Night Drive") },
    { rank: 2, previousRank: null, track: catalogTrack("t2", "Glass Rain") },
  ],
};
const CATALOG_TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana",
  releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: "Synthwave", durationMs: 185000,
  publishedAt: "2026-11-27T00:00:00Z",
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: ["Edited"],
    disclosureText: null, summary: "Made with AI: Suno (v5). AI-generated vocals. Edited by a person." },
  // AI detection P5: the scored panel, so the meter and its text are scanned by axe in both colour schemes.
  aiDetection: { state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92, instrumentalAiPercent: null, partialAnalysis: true, analyzedSeconds: 300, scannedAt: "2026-11-27T00:00:00Z", detectorVersion: "v4.3" },
};
const CATALOG_RELEASE = {
  id: "r1", title: "Night Drive EP", slug: "night-drive-ep", creatorName: "Ana Kola", creatorSlug: "ana",
  publishedAt: "2026-11-27T00:00:00Z",
  tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", durationMs: 185000, generatorName: "Suno" }],
};
const CATALOG_GENRE = {
  id: "g1", name: "Synthwave", slug: "synthwave",
  tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno" }],
};

const CATALOG_CREATOR = {
  id: "a1", name: "Ana Kola", slug: "ana", bio: "Synthwave from Tirana.", profileImageUrl: null,
  socialLinks: [{ platform: "YouTube", handle: "anakola", isVerified: true, profileUrl: "https://www.youtube.com/@anakola" }],
  tracks: [catalogTrack("t1", "Night Drive")],
  releases: [{ id: "r1", title: "Night Drive EP", slug: "night-drive-ep", publishedAt: "2026-11-27T00:00:00Z", trackCount: 1 }],
};

interface ThemedCatalogPage {
  name: string;
  path: string;
  mock: (page: Page) => Promise<void>;
  ready: (page: Page) => Promise<void>;
}

/** The catalog front page's five reads (UX2): with data, or all empty (a new catalog). */
async function mockHome(page: Page, empty: boolean) {
  const emptyChart = { ...CATALOG_CHART, entries: [] };
  await page.route("**/api/v1/charts/*", (r) => r.fulfill(json(empty ? emptyChart : CATALOG_CHART)));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: empty ? [] : [catalogTrack("t5", "Fresh One")] })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: empty ? [] : [{ id: "g1", name: "Synthwave", slug: "synthwave" }] })));
}

const THEMED_CATALOG_PAGES: ThemedCatalogPage[] = [
  {
    name: "home",
    path: "/",
    mock: (page) => mockHome(page, false),
    ready: (page) => expect(page.getByRole("link", { name: "Fresh One" })).toBeVisible(),
  },
  {
    name: "home, empty catalog",
    path: "/",
    mock: (page) => mockHome(page, true),
    ready: (page) => expect(page.getByText("No music yet")).toBeVisible(),
  },
  {
    name: "chart",
    path: "/charts/top-100",
    mock: (page) => page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(CATALOG_CHART))),
    ready: (page) => expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible(),
  },
  {
    name: "genre",
    path: "/genre/synthwave",
    mock: (page) => page.route("**/api/v1/genres/synthwave", (r) => r.fulfill(json(CATALOG_GENRE))),
    ready: (page) => expect(page.getByRole("heading", { level: 1, name: "Synthwave" })).toBeVisible(),
  },
  {
    name: "track",
    path: "/track/night-drive",
    mock: (page) => page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(CATALOG_TRACK))),
    ready: (page) => expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible(),
  },
  {
    name: "release",
    path: "/release/night-drive-ep",
    mock: (page) => page.route("**/api/v1/releases/night-drive-ep", (r) => r.fulfill(json(CATALOG_RELEASE))),
    ready: (page) => expect(page.getByRole("heading", { level: 1, name: "Night Drive EP" })).toBeVisible(),
  },
  {
    name: "creator",
    path: "/artist/ana",
    mock: (page) => page.route("**/api/v1/creators/ana", (r) => r.fulfill(json(CATALOG_CREATOR))),
    ready: (page) => expect(page.getByRole("heading", { level: 1, name: "Ana Kola" })).toBeVisible(),
  },
];

test.describe("After Hours palette — public catalog layout (UX1)", () => {

  for (const p of THEMED_CATALOG_PAGES) {
    test(`public catalog ${p.name} page (${p.path}) renders the After Hours palette and passes axe`, async ({ page }) => {
      await mockApiFallback(page);
      await p.mock(page);
      await page.goto(p.path);
      await p.ready(page);
      const mode = await colourScheme(page);

      await expect(page.locator('[data-theme="after-hours"]')).toHaveCount(1);
      expect(await paintedBackground(page, '[data-theme="after-hours"]')).toBe(AFTER_HOURS[mode].canvas);
      expect(await page.evaluate(() => document.documentElement.hasAttribute("data-theme"))).toBe(false);
      await assertNoViolations(new AxeBuilder({ page }), page);
    });
  }

  test("the track page's Report dialog, portalled to <body>, renders the After Hours palette and passes axe", async ({ page }) => {
    await mockApiFallback(page);
    await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(CATALOG_TRACK)));
    await page.goto("/track/night-drive");
    await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
    const mode = await colourScheme(page);

    await page.getByRole("button", { name: "Report" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await expect.poll(() => dialog.evaluate((el) => el.getAnimations().length)).toBe(0);
    // (Proves the premise: the dialog is NOT inside the themed subtree.)
    expect(await page.evaluate(() => Boolean(document.querySelector('[role="dialog"]')?.closest("[data-theme]")))).toBe(false);
    // DialogContent paints bg-background, i.e. the After Hours canvas (the help sheet test above asserts the same).
    expect(await paintedBackground(page, '[role="dialog"]')).toBe(AFTER_HOURS[mode].canvas);
    await assertNoViolations(new AxeBuilder({ page }).include('[role="dialog"]'), page);
  });

});
