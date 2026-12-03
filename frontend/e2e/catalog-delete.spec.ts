import { test, expect, type Page } from "@playwright/test";
import { ADMIN_TOKEN, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

// D19 P3–P4: the delete flow in a real browser, with the API mocked by page.route as a small stateful stand-in (as in
// risk-areas-flows.spec.ts). The backend half (soft delete, 410, effects, restore rules) is covered by
// CatalogDeleteEndpointTests and CatalogRestoreEndpointTests on a real database.

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-12-01T10:00:00Z";
const QUOTA = { tier: "New", items: [], uploadsPerDayResetsAt: null };

const trackFixture = (id: string, title: string, status = "Processed") => ({
  id, releaseId: "r1", title, slug: id, status, genreId: null, publishedAt: null, createdAt: NOW, updatedAt: NOW,
  originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null,
});

async function creatorCatalog(page: Page) {
  const release = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, deleteBlockedReason: null };
  let tracks = [trackFixture("t1", "Night Drive"), trackFixture("t2", "Glass Rain")];
  let releaseDeleted = false;
  const deletes: string[] = [];
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/creator/releases*", (r) =>
    r.fulfill(json({ items: releaseDeleted ? [] : [{ release, tracks }], totalCount: releaseDeleted ? 0 : 1, page: 1, pageSize: 20 })));
  await page.route("**/api/v1/creator/releases/r1", (r) => {
    deletes.push("release r1");
    releaseDeleted = true;
    return r.fulfill({ status: 204, body: "" });
  });
  await page.route("**/api/v1/creator/tracks/t1", (r) => {
    if (r.request().method() === "DELETE") {
      deletes.push("track t1");
      tracks = tracks.filter((t) => t.id !== "t1");
      return r.fulfill({ status: 204, body: "" });
    }
    return r.fulfill(json(tracks.find((t) => t.id === "t1") ?? trackFixture("t1", "Night Drive")));
  });
  await page.route("**/api/v1/creator/tracks/t1/provenance", (r) => r.fulfill(json({ trackId: "t1", provenance: null,
    currentAttestation: { version: 0, text: "[PLACEHOLDER]", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false })));
  await page.route("**/api/v1/creator/tracks/t1/ai-detection", (r) => r.fulfill(json({ state: "NotScanned", latest: null, reviewRequested: false })));
  await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json({ trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0,
    filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0, notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null })));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json(QUOTA)));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([])));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  return deletes;
}

test("a creator deletes a draft track from its page and lands back on My Tracks without it", async ({ page }) => {
  const deletes = await creatorCatalog(page);
  await page.goto("/creator/tracks/t1");
  await expect(page.getByRole("heading", { level: 2, name: "Delete this track" })).toBeVisible();

  await page.getByRole("button", { name: "Delete track" }).click();
  const dialog = page.getByRole("alertdialog");
  await expect(dialog).toContainText("It will be removed from your catalog. This can't be undone.");
  await dialog.getByRole("button", { name: "Delete track" }).click();

  await expect(page).toHaveURL(/\/creator\/tracks$/);
  await expect(page.getByRole("link", { name: "Glass Rain", exact: true })).toBeVisible();
  await expect(page.getByRole("link", { name: "Night Drive", exact: true })).toHaveCount(0);
  expect(deletes).toEqual(["track t1"]);
});

// SF2 (D29): on a small phone every track row still shows its next step, at least 44 px tall (project target).
test("My Tracks rows show a visible Manage action at 360 px", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 780 });
  await creatorCatalog(page);
  await page.goto("/creator/tracks");
  for (const title of ["Night Drive", "Glass Rain"]) {
    const action = page.getByRole("link", { name: `Manage ${title}` });
    await expect(action).toBeVisible();
    await expect(action).toHaveText("Manage");
    await expect(action).toHaveAttribute("href", /\/creator\/tracks\/t[12]$/);
    const box = await action.boundingBox();
    expect(box?.height ?? 0).toBeGreaterThanOrEqual(44);
    expect((box?.x ?? 0) + (box?.width ?? 0)).toBeLessThanOrEqual(360);
  }
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});

test("a creator deletes a release with its tracks from My Tracks", async ({ page }) => {
  const deletes = await creatorCatalog(page);
  await page.goto("/creator/tracks");
  await expect(page.getByText("Night Drive EP")).toBeVisible();

  await page.getByRole("button", { name: "Delete release Night Drive EP" }).click();
  const dialog = page.getByRole("alertdialog");
  await expect(dialog).toContainText("This deletes the release and its 2 tracks.");
  await dialog.getByRole("button", { name: "Delete release" }).click();

  await expect(page.getByText("No releases yet")).toBeVisible();
  expect(deletes).toEqual(["release r1"]);
});

test("an admin restores a deleted release from Recently deleted", async ({ page }) => {
  let items = [
    { id: "r9", type: "Release", title: "Lost EP", creatorName: "Ana Kola", deletedAt: NOW, daysLeft: 30, storagePurged: false, trackCount: 2 },
  ];
  const restores: string[] = [];
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/platform/catalog/deleted*", (r) => r.fulfill(json({ items, totalCount: items.length, page: 1, pageSize: 25, restoreDays: 30 })));
  await page.route("**/api/v1/platform/catalog/releases/r9/restore", (r) => {
    restores.push("r9");
    items = [];
    return r.fulfill({ status: 204, body: "" });
  });
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto("/platform/recently-deleted");
  await expect(page.getByRole("heading", { level: 1, name: "Recently deleted" })).toBeVisible();
  await expect(page.getByRole("cell", { name: "Release (2 tracks)" })).toBeVisible();

  await page.getByRole("button", { name: "Restore Lost EP" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Restore" }).click();

  await expect(page.getByText("Nothing was deleted in the last 30 days.")).toBeVisible();
  expect(restores).toEqual(["r9"]);
});
