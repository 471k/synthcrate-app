import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { ADMIN_TOKEN, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback, v1Parts } from "./helpers";

// AI detection (overnight-prompt-ai-detection-2026-11-28 P5/P7): the creator's scan view moving from "Scan queued" to
// a scored result, the public panel a guest sees, and their accessibility in both colour-scheme projects. The API is
// mocked by Playwright routes like the rest of this suite; the backend half is covered by AiDetectionJobTests and
// AiDetectionEndpointTests on a real database.

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-11-28T09:00:00Z";
const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

const NOT_SCANNED = {
  state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null,
};
const SCORED = {
  state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: NOW, detectorVersion: "v4.3",
};
const PUBLIC_TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa",
  releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null, durationMs: 185000, publishedAt: NOW,
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: [], disclosureText: null,
    summary: "Made with AI: Suno (v5). Fully AI. AI-generated vocals. Not edited or arranged by a person.",
    parts: v1Parts("SyntheticVocals"), classification: "FullyAi" },
  aiDetection: SCORED,
};
const CREATOR_TRACK = {
  id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Published", genreId: null, publishedAt: NOW,
  createdAt: NOW, updatedAt: NOW, originalBytes: 2_400_000, originalContentType: "audio/flac", failureReason: null,
  inspectionPending: false, publishBlockedReason: null,
};

async function assertNoViolations(page: Page, include?: string) {
  const builder = new AxeBuilder({ page }).withTags(WCAG_TAGS);
  const results = await (include ? builder.include(include) : builder).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help}`)).toEqual([]);
}

async function mockCreatorTrack(page: Page, detection: () => Record<string, unknown>) {
  await page.route("**/api/v1/creator/tracks/t1", (r) => r.fulfill(json(CREATOR_TRACK)));
  await page.route("**/api/v1/creator/tracks/t1/ai-detection", (r) => r.fulfill(json(detection())));
  await page.route("**/api/v1/creator/tracks/t1/provenance", (r) => r.fulfill(json({ trackId: "t1", provenance: null,
    currentAttestation: { version: 0, text: "[PLACEHOLDER] text", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false })));
  await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json({ trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0,
    filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0, notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null })));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
}

test.describe("AI detection", () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  });

  test("a creator sees the scan queued after upload, then the scored result after a refetch, and the view passes axe", async ({ page }) => {
    await mockApiFallback(page);
    let calls = 0;
    await mockCreatorTrack(page, () => {
      calls++;
      return calls === 1
        ? { public: NOT_SCANNED, hiddenByAdmin: false, latestStatus: "Pending", latestFailureCode: null, probabilityAi: null, confidence: null,
            declaredGenerator: "Suno", declaredVocals: "SyntheticVocals", reviewRequestOpen: false, hasCompletedScan: false, nextRescanDue: null }
        : { public: SCORED, hiddenByAdmin: false, latestStatus: "Completed", latestFailureCode: null, probabilityAi: 97.4, confidence: 91.6,
            declaredGenerator: "Suno", declaredVocals: "SyntheticVocals", reviewRequestOpen: false, hasCompletedScan: true, nextRescanDue: "2026-12-28T09:00:00Z" };
    });
    await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
    await page.goto("/creator/tracks/t1");

    const panel = page.locator('[data-tour="creator-ai-detection-panel"]');
    await expect(panel.getByText("Scan queued")).toBeVisible();
    await expect(panel.getByRole("button", { name: "Ask for a review" })).toHaveAttribute("aria-disabled", "true");

    await page.reload();
    await expect(panel.getByText("75% AI involvement")).toBeVisible();
    await expect(panel.getByRole("meter", { name: "AI involvement 75 percent" })).toBeVisible();
    await expect(panel.getByText("Suno, vocals 92% AI")).toBeVisible();
    await assertNoViolations(page, '[data-tour="creator-ai-detection-panel"]');
  });

  test("a guest sees the declared label and the detection in one block on a track page, and it passes axe", async ({ page }) => {
    await mockApiFallback(page);
    await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(PUBLIC_TRACK)));
    await page.goto("/track/night-drive");

    // D39 LD1/LD2: one region, an h2, then "Declared by the creator" (label first) and "Detected" as h3s.
    const block = page.getByRole("region", { name: "How this track was made" });
    await expect(block.getByRole("heading", { level: 3 })).toHaveText(["Declared by the creator", "Detected"]);
    await expect(block.getByRole("group", { name: "Declared by the creator" }).getByText("Fully AI.")).toBeVisible();
    const panel = page.locator('[data-tour="listener-ai-score"]');
    await expect(panel.getByRole("heading", { name: "Detected" })).toBeVisible();
    await expect(panel.getByText(/Automated estimate by SH Labs.*It can be wrong\./)).toBeVisible();
    await expect(panel.getByText("75% AI involvement")).toBeVisible();
    await expect(panel.getByRole("meter", { name: "AI involvement 75 percent" })).toBeVisible();
    await expect(panel.getByRole("link", { name: "What this means" })).toHaveAttribute("href", "/user-manual/index.html#listener-ai-detection-score");
    await assertNoViolations(page);
  });

  test("an admin rescans and hides a score, the guest view switches to under review, and the admin page passes axe", async ({ page }) => {
    await mockApiFallback(page);
    let hidden = false;
    let rescans = 0;
    const scan = {
      id: "s1", trackId: "t1", trackTitle: "Night Drive", trackSlug: "night-drive", creatorName: "Rafaela Costa", trigger: "Upload",
      status: "Completed", priority: 0, attempts: 1, requestedAt: NOW, startedAt: NOW, completedAt: NOW, nextAttemptAt: null, vendor: "ShLabs",
      vendorModelVersion: "v4.3", audioSource: "full", durationSeconds: 185, analyzedDurationSeconds: null, probabilityAi: 97.3, confidence: 91.2,
      prediction: "PureAi", mostLikelyGenerator: "Suno", vocalsAiProbability: 93.5, instrumentalAiProbability: null, windowCount: 18,
      aiWindowCount: 15, aiInvolvementPercent: 83, meanWindowAiScore: 78.4, chunkThresholdUsed: 50, failureCode: null,
    };
    await page.route("**/api/v1/platform/ai-detection/status", (r) => r.fulfill(json({
      enabled: true, configured: true, vendorTermsReviewed: false, vendor: "ShLabs", usedToday: 12, limitPerDay: 500, usedThisMonth: 140,
      limitPerMonth: 10000, vendorRemainingDaily: 488, vendorRemainingMonthly: 9860, pausedUntil: null, pending: 0, failedLast7Days: 0,
      tracksInScope: 900, rescanIntervalDays: 30, backlogFitsInterval: true, fullRescanDays: 2 })));
    await page.route("**/api/v1/platform/ai-detection/scans*", (r) => r.fulfill(json({
      items: [{ ...scan, scoreHidden: hidden, scoreHiddenReason: hidden ? "Creator disputes the scan" : null }], totalCount: 1, page: 1, pageSize: 50 })));
    await page.route("**/api/v1/platform/tracks/t1/ai-detection/rescan", (r) => { rescans++; return r.fulfill(json({ ...scan, id: "s2", status: "Pending", trigger: "AdminRequest", scoreHidden: false, scoreHiddenReason: null })); });
    await page.route("**/api/v1/platform/tracks/t1/ai-detection/visibility", (r) => {
      hidden = (r.request().postDataJSON() as { hidden: boolean }).hidden;
      return r.fulfill({ status: 204, body: "" });
    });
    await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json({ ...PUBLIC_TRACK,
      aiDetection: hidden ? { ...NOT_SCANNED, state: "Hidden" } : SCORED })));

    await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
    await page.goto("/platform/ai-detection");
    await expect(page.getByText(/Legal must review SH Labs' data terms/)).toBeVisible();
    const row = page.getByRole("row").filter({ hasText: "Night Drive" });
    await expect(row).toBeVisible();
    await assertNoViolations(page);

    // Rescan: cancel returns focus to the button; confirm queues it.
    const rescan = row.getByRole("button", { name: "Rescan now" });
    await rescan.click();
    await page.getByRole("alertdialog").getByRole("button", { name: "Cancel" }).click();
    await expect(rescan).toBeFocused();
    await rescan.click();
    const confirm = page.getByRole("alertdialog");
    await assertNoViolations(page, '[role="alertdialog"]');
    await confirm.getByRole("button", { name: "Rescan now" }).click();
    await expect(page.getByText('A new scan is queued for "Night Drive".')).toBeAttached();
    expect(rescans).toBe(1);

    // Hide: a reason is required, then the public page says the score is under review.
    await row.getByRole("button", { name: "Hide public score" }).click();
    const dialog = page.getByRole("alertdialog");
    await dialog.getByRole("button", { name: "Hide public score" }).click();
    await expect(dialog.getByText("Give a reason for hiding the score.")).toBeVisible();
    await dialog.getByLabel("Reason").fill("Creator disputes the scan");
    await dialog.getByRole("button", { name: "Hide public score" }).click();
    await expect(row.getByRole("button", { name: "Show public score" })).toBeVisible();

    await page.evaluate(() => { localStorage.clear(); sessionStorage.clear(); });
    await page.goto("/track/night-drive");
    await expect(page.getByText("The score for this track is under review.")).toBeVisible();
    await expect(page.getByRole("meter")).toHaveCount(0);
    await assertNoViolations(page);
  });

  for (const width of [320, 360]) {
    test(`at ${width} px the public panel and the admin page fit without sideways scrolling`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      await mockApiFallback(page);
      await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(PUBLIC_TRACK)));
      await page.goto("/track/night-drive");
      await expect(page.getByText("75% AI involvement")).toBeVisible();
      const overflow = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(await overflow()).toBeLessThanOrEqual(0);
      // The panel's link meets the project's 44 px target goal (WCAG 2.2's own minimum is 24 px).
      const box = await page.getByRole("link", { name: "What this means" }).boundingBox();
      expect(box?.height ?? 0).toBeGreaterThanOrEqual(44);

      await page.route("**/api/v1/platform/ai-detection/status", (r) => r.fulfill(json({
        enabled: true, configured: false, vendorTermsReviewed: false, vendor: "ShLabs", usedToday: 0, limitPerDay: 500, usedThisMonth: 0,
        limitPerMonth: 10000, vendorRemainingDaily: null, vendorRemainingMonthly: null, pausedUntil: null, pending: 0, failedLast7Days: 0,
        tracksInScope: 0, rescanIntervalDays: 30, backlogFitsInterval: true, fullRescanDays: null })));
      await page.route("**/api/v1/platform/ai-detection/scans*", (r) => r.fulfill(json({ items: [], totalCount: 0, page: 1, pageSize: 50 })));
      await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
      await page.goto("/platform/ai-detection");
      await expect(page.getByText("No scans yet. New uploads are scanned within minutes when detection is configured.")).toBeVisible();
      expect(await overflow()).toBeLessThanOrEqual(0);
    });
  }
});
