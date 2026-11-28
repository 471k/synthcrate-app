import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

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
    summary: "Made with AI: Suno (v5). AI-generated vocals. Not edited by a person." },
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

  test("a guest sees the public AI detection panel on a track page, and it passes axe", async ({ page }) => {
    await mockApiFallback(page);
    await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(PUBLIC_TRACK)));
    await page.goto("/track/night-drive");

    const panel = page.locator('[data-tour="listener-ai-score"]');
    await expect(panel.getByRole("heading", { name: "AI detection" })).toBeVisible();
    await expect(panel.getByText("75% AI involvement")).toBeVisible();
    await expect(panel.getByRole("meter", { name: "AI involvement 75 percent" })).toBeVisible();
    await expect(panel.getByRole("link", { name: "What this means" })).toHaveAttribute("href", "/user-manual/index.html#listener-ai-detection-score");
    await assertNoViolations(page);
  });
});
