import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import {
  ARTIST_ID, ADMIN_TOKEN, CREATOR_TOKEN, LANDING,
  artistFixture, genreOptionsOf, mockApiFallback, mockGenreOptions, loginAs, v1Parts,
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

/** `/discover`'s three reads (UX4): a page of tracks, the genre list and the generator list. */
async function mockDiscover(page: Page) {
  // D58: the rows carry their five part origins, so axe scans the lines and the key in both colour schemes.
  const row = (id: string, title: string) => ({ id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno", partOrigins: "AHSNH" });
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [row("t1", "Night Drive"), row("t2", "Glass Rain")], page: 2, pageSize: 20, totalCount: 85 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Synthwave", slug: "synthwave" }] })));
  await mockGenreOptions(page, genreOptionsOf([{ id: "g1", name: "Synthwave", slug: "synthwave" }]));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
}
/** The signed-in creator on their own profile. */
async function openOwnProfile(page: Page, tab = "") {
  await mockApiFallback(page);
  const artist = artistFixture();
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

  test("Discover with tracks and filters has no violations", async ({ page }) => {
    await mockApiFallback(page);
    await mockDiscover(page);
    await page.goto("/discover?genre=synthwave&page=2");
    await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();
    await expect(page.getByRole("navigation", { name: "Pagination" })).toBeVisible();
    await assertNoViolations(new AxeBuilder({ page }), page);
  });

  test("a creator's own profile, on each tab, has no violations", async ({ page }) => {
    await openOwnProfile(page);
    await assertNoViolations(new AxeBuilder({ page }), page);
    for (const name of ["Social"]) {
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
// A toast paints --color-popover / --color-popover-foreground / --color-border (index.css). (The unscoped values are
// pinned by toastTheme.test.ts since UX7 left no unscoped SPA page to render a toast on.)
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

test.describe("After Hours palette — every SPA page (UX7; the role layouts first, DEC01)", () => {

  // The Portfolio tab's category select was the portalled list here until UX5 removed the tab (2026-11-28); the
  // header's "More" dropdown (a Radix DropdownMenu, shown when the header folds at narrow widths) stands in for it.
  test("themed screen and its portalled overlays (dropdown menu, help sheet) render the scoped palette and pass axe", async ({ page }) => {
    await page.setViewportSize({ width: 375, height: 800 });
    await openOwnProfile(page);
    const mode = await colourScheme(page);
    const palette = AFTER_HOURS[mode];

    // The layout root carries the scope and paints the After Hours canvas…
    await expect(page.locator('[data-theme="after-hours"]')).toHaveCount(1);
    expect(await paintedBackground(page, '[data-theme="after-hours"]')).toBe(palette.canvas);
    // …while <html>/<body> themselves stay unscoped (no global theme).
    expect(await page.evaluate(() => document.documentElement.hasAttribute("data-theme"))).toBe(false);
    expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe(UNSCOPED_BACKGROUND[mode]);

    // Dropdown menu: Radix portals the menu to <body>, outside the app's wrapper.
    await page.getByRole("button", { name: "More: help and more" }).click();
    await page.getByRole("menu").waitFor({ state: "visible", timeout: 5_000 });
    // (Proves the premise: the menu is NOT inside the themed subtree.)
    expect(await page.evaluate(() => Boolean(document.querySelector('[role="menu"]')?.closest("[data-theme]")))).toBe(false);
    expect(await paintedBackground(page, '[role="menu"]')).toBe(palette.surface);
    // Scanned on the overlay itself: with a Radix modal open, the rest of the page is aria-hidden on purpose.
    await assertNoViolations(new AxeBuilder({ page }).include('[role="menu"]'), page);
    await page.keyboard.press("Escape");
    await expect(page.getByRole("menu")).toHaveCount(0);

    // Help sheet: a Radix Dialog, also portalled to <body> (desktop width, where the header shows its own Help button).
    await page.setViewportSize({ width: 1280, height: 900 });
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
  // UX7 (2026-11-28): there is no unscoped SPA page left, so only the in-scope half remains. The unscoped toast
  // tokens are still pinned by toastTheme.test.ts (unit, CSS parsing).
  test("toasts paint the After Hours palette, and pass axe", async ({ page }) => {
    const settledToast = async (text: RegExp) => {
      const toast = page.locator("[data-sonner-toast]").filter({ hasText: text }).first();
      await expect(toast).toBeVisible({ timeout: 10_000 });
      await waitForToastsToSettle(page);
      return toast.evaluate((el) => {
        const s = getComputedStyle(el);
        return { bg: s.backgroundColor, color: s.color, border: s.borderTopColor, themed: Boolean(el.closest("[data-theme]")) };
      });
    };

    // ── A profile save the mocked API rejects fires a real toast.error. ──
    // The edit form is taller than the viewport; since SF8 (D29) the page scrolls clear of the cookie banner, so the
    // banner stays up here (D16 accepted cookies first only to get Save Changes out from under it).
    await openOwnProfile(page);
    const mode = await colourScheme(page);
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
    // UX7: the toaster now mounts inside AppThemeScope, so it inherits the scope directly.
    expect(inside).toEqual({ ...AFTER_HOURS_TOAST[mode], themed: true });
    await assertNoViolations(new AxeBuilder({ page }).include("[data-sonner-toaster]"), page);
  });

  // UX7: one wrapper in main.tsx themes every SPA page, signed out and signed in.
  test("every SPA page renders the After Hours palette and passes axe", async ({ page }) => {
    // PD64: axe on every SPA page takes ~25 s of the 30 s budget; slow() triples it.
    test.slow();
    await mockApiFallback(page);
    await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
    await mockDiscover(page);
    const mode = await (async () => { await page.goto("/login"); return colourScheme(page); })();
    const check = async (path: string) => {
      await expect(page.locator('[data-theme="after-hours"]'), path).toHaveCount(1);
      expect(await paintedBackground(page, '[data-theme="after-hours"]'), path).toBe(AFTER_HOURS[mode].canvas);
      expect(await page.evaluate(() => document.documentElement.hasAttribute("data-theme")), path).toBe(false);
      await assertNoViolations(new AxeBuilder({ page }), page);
    };
    // UX9 (2026-11-28): /features and /faq were deleted (they redirect home); /contact and /terms stand in for them.
    for (const path of ["/login", "/register", "/creator-register", "/contact", "/terms", "/privacy", "/discover", "/no-such-page"]) {
      await page.goto(path);
      await page.waitForLoadState("networkidle");
      await expect(page.getByRole("heading").first(), path).toBeVisible();
      await check(path);
    }
    // One signed-in screen.
    await openOwnProfile(page);
    await check("/artists/{id}");
  });

});

// ── After Hours on the public catalog (UX1, 2026-11-28) ─────────────────────────────────
// PublicCatalogLayout carries the scope on the public catalog route families. Each page below is mocked to a loaded
// state, then checked for exactly one scope, the After Hours canvas, an unscoped <html>, and a clean axe scan.

const catalogTrack = (id: string, title: string) => ({
  id, title, slug: title.toLowerCase().replace(/ /g, "-"), creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
  // D24 DP3: every catalog row carries its length, date, genre and vocals.
  coverUrl: null, durationMs: 185000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Synthwave", genreSlug: "synthwave", vocalsMode: "SyntheticVocals",
  // D58: the five part origins, so the chart, genre and creator scans include the lines.
  partOrigins: "AHSNH",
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
    disclosureText: null, summary: "Made with AI: Suno (v5). Fully AI. AI-generated vocals. Edited by a person.",
    parts: v1Parts("SyntheticVocals", ["Edited"]), classification: "FullyAi" },
  // AI detection P5: the scored panel, so the meter and its text are scanned by axe in both colour schemes.
  aiDetection: { state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92, instrumentalAiPercent: null, partialAnalysis: true, analyzedSeconds: 300, scannedAt: "2026-11-27T00:00:00Z", detectorVersion: "v4.3" },
};
const CATALOG_RELEASE = {
  id: "r1", title: "Night Drive EP", slug: "night-drive-ep", creatorName: "Ana Kola", creatorSlug: "ana",
  publishedAt: "2026-11-27T00:00:00Z",
  tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", durationMs: 185000, generatorName: "Suno", partOrigins: "AHSNH" }],
};
const CATALOG_GENRE = {
  id: "g1", name: "Synthwave", slug: "synthwave",
  tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno", partOrigins: "AHSNH" }],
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
  await mockGenreOptions(page, genreOptionsOf(empty ? [] : [{ id: "g1", name: "Synthwave", slug: "synthwave" }]));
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

// D24 P3: the shared track row. axe on each catalog list with a row's provenance panel open, then its actions menu
// open (portalled to <body>), and the 360 px check: no sideways scroll, both row buttons at least 44×44 (project target).
test.describe("Shared track row (D24)", () => {
  const DISCOVER: ThemedCatalogPage = {
    name: "discover", path: "/discover?genre=synthwave&page=2",
    mock: (page) => mockDiscover(page),
    ready: (page) => expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible(),
  };
  const ROW_PAGES = [DISCOVER, ...THEMED_CATALOG_PAGES.filter((p) => ["chart", "genre", "creator", "release"].includes(p.name))];

  for (const p of ROW_PAGES) {
    test(`${p.name} page: axe passes with a row's provenance panel open, then its actions menu open`, async ({ page }) => {
      await mockApiFallback(page);
      await p.mock(page);
      await page.goto(p.path);
      await p.ready(page);

      await page.getByRole("button", { name: "How Night Drive was made" }).click();
      await expect(page.getByRole("group", { name: "How this track was made" })).toBeVisible();
      await assertNoViolations(new AxeBuilder({ page }), page);
      await page.keyboard.press("Escape");
      await expect(page.getByRole("group", { name: "How this track was made" })).toBeHidden();

      await page.getByRole("button", { name: "More actions for Night Drive" }).click();
      const menu = page.getByRole("menu");
      await expect(menu).toBeVisible();
      await expect.poll(() => menu.evaluate((el) => el.getAnimations().length)).toBe(0);
      await expect(menu.getByRole("menuitem", { name: "Copy link" })).toBeVisible();
      await assertNoViolations(new AxeBuilder({ page }), page);
    });
  }

  // PD156: the key above the list holds a link now.
  test("Discover and a chart pass axe with the five-lines key and its link, at 1280 and 360", async ({ page }) => {
    await mockApiFallback(page);
    await mockDiscover(page);
    await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(CATALOG_CHART)));
    for (const path of ["/discover", "/charts/top-100"]) {
      for (const width of [1280, 360]) {
        await page.setViewportSize({ width, height: 800 });
        await page.goto(path);
        await expect(page.getByTestId("provenance-lines-key").getByRole("link", { name: "What the five parts are" })).toBeVisible();
        await assertNoViolations(new AxeBuilder({ page }), page);
      }
    }
  });

  test("at 360 px a chart has no sideways scroll, and each row's two buttons measure at least 44×44", async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 800 });
    await mockApiFallback(page);
    await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json(CATALOG_CHART)));
    await page.goto("/charts/top-100");
    await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();

    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow, "document scrolls sideways").toBeLessThanOrEqual(0);
    for (const name of ["How Night Drive was made", "More actions for Night Drive"]) {
      const box = await page.getByRole("button", { name }).boundingBox();
      expect(box, name).not.toBeNull();
      expect(box!.width, `${name} width`).toBeGreaterThanOrEqual(44);
      expect(box!.height, `${name} height`).toBeGreaterThanOrEqual(44);
    }
    // The table cells are hidden below page-lg; the row keeps the 56 px height.
    const rowHeight = await page.getByRole("list", { name: "Top 100 entries" }).locator("li").first().evaluate((el) => el.getBoundingClientRect().height);
    expect(rowHeight).toBeGreaterThanOrEqual(56);
  });
});

// D58 (PD131): the track page's "Declared by the creator" list draws each part's line beside its value from sm (under
// it below sm), aria-hidden; the page passes axe with them in both colour schemes.
test("a track page draws one line per declared part and passes axe, at 1280 and 390", async ({ page }) => {
  await mockApiFallback(page);
  await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(CATALOG_TRACK)));
  await page.goto("/track/night-drive");
  await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 900 });
    const list = page.locator('[data-tour="listener-provenance-lines"]');
    const lines = list.getByTestId("provenance-line");
    await expect(lines).toHaveCount(5);
    for (const line of await lines.all()) await expect(line).toBeVisible();
    // Beside the value from sm; under it below sm.
    const value = (await list.getByText("Made by a person", { exact: true }).first().boundingBox())!;
    const lastLine = (await lines.last().boundingBox())!;
    if (width === 1280) expect(lastLine.x, "beside the value").toBeGreaterThan(value.x);
    else expect(lastLine.y, "under the value").toBeGreaterThanOrEqual(value.y + value.height - 1);
    await assertNoViolations(new AxeBuilder({ page }), page);
  }
});
