import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { ADMIN_TOKEN, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback, v1Parts } from "./helpers";

// Risk-areas P8: WCAG 2.1 AA scans (axe, already in the project) of the views added in P2–P7, in both colour schemes
// (the playwright projects), plus the report dialog opened. API mocked as in the rest of the suite.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-11-28T09:00:00Z";
const TRACK_REF = { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", generatorName: "Suno" };

async function scan(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

async function publicMocks(page: Page) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json({ ...TRACK_REF, releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep",
    genreName: "Synthwave", durationMs: 185000, publishedAt: NOW, provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "Instrumental",
      humanEditing: [], disclosureText: null, summary: "Made with AI: Suno (v5). Fully AI. Instrumental. Not edited or arranged by a person.",
      parts: v1Parts("Instrumental"), classification: "FullyAi" },
    aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null } })));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({ chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23",
    periodEnd: "2026-11-29", version: 2, computedAt: NOW, nextCursor: null,
    entries: [{ rank: 1, previousRank: 3, track: TRACK_REF }, { rank: 2, previousRank: null, track: { ...TRACK_REF, id: "t2", title: "Low Tide", slug: "low-tide" } }] })));
  await page.route("**/api/v1/releases/night-drive-ep", (r) => r.fulfill(json({ id: "r1", title: "Night Drive EP", slug: "night-drive-ep",
    creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", publishedAt: NOW, tracks: [{ id: "t1", title: "Night Drive", slug: "night-drive", durationMs: 185000, generatorName: "Suno" }] })));
  await page.route("**/api/v1/genres/synthwave", (r) => r.fulfill(json({ id: "g1", name: "Synthwave", slug: "synthwave", tracks: [TRACK_REF] })));
}

test.describe("risk-areas views: WCAG 2.1 AA", () => {
  for (const path of ["/track/night-drive", "/charts/top-100", "/release/night-drive-ep", "/genre/synthwave"]) {
    test(`public ${path} has no axe violations`, async ({ page }) => {
      await publicMocks(page);
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      await scan(page);
    });
  }

  test("the report dialog, with the rights-claim fields open, has no axe violations", async ({ page }) => {
    await publicMocks(page);
    await page.goto("/track/night-drive");
    await page.getByRole("button", { name: "Report" }).click();
    await page.getByRole("dialog").getByLabel(/what is wrong/i).selectOption("RightsClaim");
    await expect(page.getByRole("dialog").getByLabel("Your email")).toBeVisible();
    await scan(page);
  });

  test("the creator's moderation notices have no axe violations", async ({ page }) => {
    await mockApiFallback(page);
    await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
    await page.route("**/api/v1/creator/moderation", (r) => r.fulfill(json([{ decisionId: "d1", action: "Hide", decidedAt: NOW, canAppeal: true,
      appealDeadline: "2026-12-28T09:00:00Z", appealStatus: null, appealOutcomeNote: null,
      statement: { decisionId: "d1", decidedAt: NOW, targetType: "Track", targetId: "t1", targetTitle: "Night Drive", action: "Hide", groundCode: "Spam",
        groundText: "[PLACEHOLDER: Legal wording pending] Spam or misleading content.", factsAndCircumstances: "Uploaded 40 times.", basedOnNotice: false,
        automatedMeans: false, territorialScope: "global", redressInfo: "[PLACEHOLDER: Legal wording pending] You can appeal this decision within 30 days.",
        appealWindowDays: 30 } }])));
    await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
    await page.goto("/creator/moderation");
    await expect(page.getByRole("heading", { name: "Moderation notices" })).toBeVisible();
    await scan(page);
  });

  test("the admin moderation queue, charts and audio cost pages have no axe violations", async ({ page }) => {
    await mockApiFallback(page);
    await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
    await page.route("**/api/v1/platform/moderation/reports?*", (r) => r.fulfill(json({ items: [{ id: "rep1", targetType: "Track", targetId: "t1",
      targetTitle: "Night Drive", reason: "RightsClaim", status: "Open", priority: "High", assignedAdminId: null, isAnonymous: true, createdAt: NOW }],
      totalCount: 1, page: 1, pageSize: 25 })));
    await page.route("**/api/v1/platform/staff-picks", (r) => r.fulfill(json([{ id: "p1", sortOrder: 1, addedAt: NOW, track: TRACK_REF, isPubliclyVisible: true }])));
    await page.route("**/api/v1/platform/audio-cost/metering", (r) => r.fulfill(json({ totalStoredBytes: 0, originalBytes: 0, renditionBytes: 0,
      previewBytes: 0, tracksWithAudio: 0, topCreators: [], qualifiedPlaysThisMonth: 0, estimatedBytesServedThisMonth: 0, servedNote: "Estimate: none yet.",
      tracksWithPreview: 0, averagePreviewBytes: 1_920_000, averageFullTrackBytes: 3_360_000 })));
    await page.route("**/api/v1/platform/audio-cost/status", (r) => r.fulfill(json({ monthToDateEstimateUsd: null, monthlyBudgetUsd: null,
      alertThresholdPercent: 80, alert: false, computedAt: null })));
    await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);

    for (const [path, heading] of [["/platform/moderation", "Moderation"], ["/platform/charts", "Charts"], ["/platform/audio-cost", "Audio cost model"]] as const) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1, name: heading })).toBeVisible();
      // The audio cost page settles (its metering card rendered) before the scan, so a crash in the card fails here.
      if (path === "/platform/audio-cost") await expect(page.getByText(/of previews served/)).toBeVisible();
      await scan(page);
    }
  });
});
