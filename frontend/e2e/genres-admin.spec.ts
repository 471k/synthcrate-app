import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { ADMIN_TOKEN, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

// D50 P4: the admin's Genres page (/platform/genres). An admin adds a sub-genre and deactivates it; the creator's picker
// then no longer offers it, while a track that already had it keeps it, marked "(no longer offered)". The API is mocked
// by a small stateful stand-in: one genre list feeds both the admin page and the picker (`/catalog/genres`), as on the
// server. The rules themselves are proved against a real database in GenreEndpointTests.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-12-07T09:00:00Z";
const ATTESTATION = { version: 0, text: "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.", isPlaceholder: true, effectiveFrom: NOW };

type Genre = { id: string; name: string; slug: string; parentGenreId: string | null; isActive: boolean; trackCount: number; visibleTrackCount: number };
const genre = (id: string, name: string, slug: string, parentGenreId: string | null = null, trackCount = 0, visibleTrackCount = 0): Genre =>
  ({ id, name, slug, parentGenreId, isActive: true, trackCount, visibleTrackCount });

function seed(): Genre[] {
  return [
    genre("g-house", "House", "house", null, 12, 9),
    genre("sg-deep-house", "Deep House", "house-deep-house", "g-house", 5, 2),
    genre("sg-tech-house", "Tech House", "house-tech-house", "g-house"),
    genre("g-techno", "Techno", "techno", null, 4, 3),
  ];
}

function track(id: string, title: string, subGenreId: string | null) {
  return { id, releaseId: "r1", title, slug: id, status: "Processed", genreId: "g-house", subGenreId, publishedAt: null, createdAt: NOW, updatedAt: NOW,
    originalBytes: 2_400_000, originalContentType: "audio/flac", failureReason: null, inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null };
}

/** One genre list behind the admin endpoints and the public options list. The first genre added gets the id "new-1". */
async function mocks(page: Page, state: { genres: Genre[]; posts: unknown[]; puts: unknown[] }) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await page.route("**/api/v1/platform/genres", (r) => {
    if (r.request().method() === "POST") {
      const body = r.request().postDataJSON() as { name: string; parentGenreId: string | null };
      state.posts.push(body);
      const family = state.genres.find((g) => g.id === body.parentGenreId) ?? null;
      const own = body.name.toLowerCase().replace(/[^a-z0-9]+/g, "-");
      const created = genre(`new-${state.posts.length}`, body.name, family ? `${family.slug}-${own}` : own, body.parentGenreId);
      state.genres = [...state.genres, created];
      return r.fulfill(json(created, 201));
    }
    return r.fulfill(json(state.genres));
  });
  await page.route("**/api/v1/platform/genres/*", (r) => {
    const id = new URL(r.request().url()).pathname.split("/").pop()!;
    const body = r.request().postDataJSON() as { name: string; isActive: boolean };
    state.puts.push({ id, ...body });
    state.genres = state.genres.map((g) => (g.id === id ? { ...g, name: body.name, isActive: body.isActive } : g));
    return r.fulfill(json(state.genres.find((g) => g.id === id)));
  });
  // Alphabetical, as the server sends it: the picker shows the list in the order it gets.
  const byName = (a: Genre, b: Genre) => a.name.localeCompare(b.name);
  await page.route("**/api/v1/catalog/genres", (r) => r.fulfill(json({
    items: state.genres.filter((g) => g.parentGenreId === null).sort(byName).map((g) => ({
      id: g.id, name: g.name, slug: g.slug, isActive: g.isActive, visibleTrackCount: g.visibleTrackCount,
      subGenres: state.genres.filter((s) => s.parentGenreId === g.id).sort(byName).map((s) => ({ id: s.id, name: s.name, slug: s.slug, isActive: s.isActive })),
    })),
  })));
  // Two of the creator's tracks in House: one that has the sub-genre the admin adds, one with none.
  await page.route("**/api/v1/creator/tracks/t-had-it", (r) => r.fulfill(json(track("t-had-it", "Acid Rain", "new-1"))));
  await page.route("**/api/v1/creator/tracks/t-plain", (r) => r.fulfill(json(track("t-plain", "Glass Rain", null))));
  await page.route("**/api/v1/creator/tracks/*/provenance", (r) => r.fulfill(json({ trackId: "t", provenance: null, currentAttestation: ATTESTATION, attestationIsCurrent: false })));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
}

async function scan(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

const rowOf = (page: Page, name: string) => page.getByRole("row").filter({ has: page.getByRole("rowheader", { name, exact: true }) });

test("an admin adds a sub-genre and deactivates it: the picker stops offering it, and a track that had it keeps it", async ({ page }) => {
  const state = { genres: seed(), posts: [] as unknown[], puts: [] as unknown[] };
  await mocks(page, state);
  await page.setViewportSize({ width: 1280, height: 900 });

  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.getByRole("link", { name: "Genres", exact: true }).click();
  await expect(page).toHaveURL(/\/platform\/genres$/);
  await expect(page.getByRole("heading", { level: 1, name: "Genres" })).toBeVisible();

  // Genres with their sub-genres under them, each with its slug, status and counts.
  await expect(page.getByRole("rowheader")).toHaveText(["House", /Deep House$/, /Tech House$/, "Techno"]);
  await expect(rowOf(page, "House").getByRole("cell")).toContainText(["house", "Active", "12", "9"]);
  await scan(page);

  // Add a sub-genre to House: the dialog shows the slug it will get.
  const addSub = rowOf(page, "House").getByRole("button", { name: "Add sub-genre to House" });
  await addSub.click();
  const dialog = page.getByRole("dialog", { name: "Add sub-genre to House" });
  await expect(dialog.getByLabel("Name")).toBeFocused();
  await dialog.getByLabel("Name").fill("Acid House");
  await expect(dialog.getByText("Slug: house-acid-house. It can't be changed later.")).toBeVisible();
  await scan(page);
  await dialog.getByRole("button", { name: "Add" }).click();
  await expect(dialog).toBeHidden();
  await expect(addSub).toBeFocused();
  expect(state.posts).toEqual([{ name: "Acid House", parentGenreId: "g-house" }]);
  const acid = rowOf(page, "Sub-genre of House: Acid House");
  await expect(acid.getByRole("cell")).toContainText(["house-acid-house", "Active"]);
  await expect(page.getByRole("rowheader")).toHaveText(["House", /Acid House$/, /Deep House$/, /Tech House$/, "Techno"]);

  // Deactivate it: the confirmation says tracks keep it.
  await acid.getByRole("button", { name: "Deactivate Acid House" }).click();
  const confirm = page.getByRole("alertdialog", { name: "Deactivate Acid House?" });
  await expect(confirm).toContainText("Tracks that already have it keep it.");
  await scan(page);
  await confirm.getByRole("button", { name: "Deactivate" }).click();
  await expect(acid.getByRole("cell")).toContainText(["house-acid-house", "Inactive"]);
  await expect(acid.getByRole("button", { name: "Reactivate Acid House" })).toBeFocused();
  expect(state.puts).toEqual([{ id: "new-1", name: "Acid House", isActive: false }]);
  await scan(page);

  // The creator's picker no longer offers it…
  await page.evaluate(() => { localStorage.clear(); sessionStorage.clear(); });
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/creator/tracks/t-plain");
  await expect(page.getByRole("heading", { level: 1, name: "Glass Rain" })).toBeVisible();
  await expect(page.getByLabel("Genre", { exact: true })).toHaveValue("g-house");
  await expect(page.getByLabel("Sub-genre").locator("option")).toHaveText(["No sub-genre", "Deep House", "Tech House"]);

  // …and the track that already had it keeps it, marked as no longer offered.
  await page.goto("/creator/tracks/t-had-it");
  await expect(page.getByRole("heading", { level: 1, name: "Acid Rain" })).toBeVisible();
  const subGenre = page.getByLabel("Sub-genre");
  await expect(subGenre).toHaveValue("new-1");
  await expect(subGenre.locator("option")).toHaveText(["No sub-genre", "Acid House (no longer offered)", "Deep House", "Tech House"]);
});

test("the Genres page at 360 px: the table scrolls inside its frame, the page doesn't, and the actions are 44 px", async ({ page }) => {
  const state = { genres: seed(), posts: [] as unknown[], puts: [] as unknown[] };
  await mocks(page, state);
  await page.setViewportSize({ width: 360, height: 780 });
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto("/platform/genres");
  await expect(page.getByRole("rowheader", { name: "House", exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), "no sideways scroll").toBeLessThanOrEqual(0);
  for (const name of ["Add genre", "Rename House", "Deactivate House", "Add sub-genre to House"]) {
    const box = (await page.getByRole("button", { name }).boundingBox())!;
    expect(box.height, name).toBeGreaterThanOrEqual(44);
  }
  await scan(page);
});
