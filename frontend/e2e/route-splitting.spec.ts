import { test, expect, type Page } from "@playwright/test";
import { ADMIN_TOKEN, LANDING, loginAs, mockApiFallback, v1Parts } from "./helpers";

// PW1 (D43): every page loads on demand. A deep link (a typed URL, a bookmark, a reload) to a lazy route must render
// its page, with no console error, for a guest and for a signed-in admin.

const NOW = "2026-12-05T10:00:00Z";
const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });
const PUBLIC_TRACK = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa",
  releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null, durationMs: 185000, publishedAt: NOW,
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: [], disclosureText: null,
    summary: "Made with AI: Suno (v5). Fully AI. AI-generated vocals. Not edited or arranged by a person.",
    parts: v1Parts("SyntheticVocals"), classification: "FullyAi" },
  aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
    instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
};

// The e2e run has no API, so a signed-in layout's SignalR hub can't connect (/hubs/... negotiate is refused) and logs
// that; it isn't a page error. Anything else logged as an error fails the test.
const SIGNALR_OFFLINE = /Failed to complete negotiation|Failed to start the connection|Error from HTTP request/;
const isHubOffline = (text: string, url: string) => SIGNALR_OFFLINE.test(text) || url.includes("/hubs/");

function collectErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on("console", (m) => {
    if (m.type() === "error" && !isHubOffline(m.text(), m.location().url)) errors.push(`${m.text()} @ ${m.location().url}`);
  });
  page.on("pageerror", (e) => errors.push(e.message));
  return errors;
}

// The admin test signs in through /login, which loads Google's sign-in script. With no client id, Google's live endpoint
// answers 403 and logs an error (seen in CI since 2026-12-05 15:07), so its script is replaced by a no-op stub, as in
// google-sign-in-loading.spec.ts: the test needs no network.
const GSI_STUB = `window.google = { accounts: { id: {
  initialize: function () {}, renderButton: function () {}, prompt: function () {}, disableAutoSelect: function () {}, cancel: function () {}
} } };`;

async function mocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("https://accounts.google.com/**", (r) => r.fulfill({ status: 200, contentType: "text/javascript", body: GSI_STUB }));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [], page: 1, pageSize: 20, totalCount: 0 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([])));
  await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json(PUBLIC_TRACK)));
  await page.route("**/api/v1/platform/moderation/reports?*", (r) => r.fulfill(json({ items: [], totalCount: 0, page: 1, pageSize: 25 })));
}

// Errors can arrive after the heading shows (a late request, a child that renders later): settle first.
async function settled(page: Page) {
  await page.waitForLoadState("networkidle");
  await page.waitForTimeout(300);
}

test("a deep link to /discover renders Discover", async ({ page }) => {
  const errors = collectErrors(page);
  await mocks(page);
  await page.goto("/discover");
  await expect(page.getByRole("heading", { level: 1, name: "Discover" })).toBeVisible();
  await settled(page);
  expect(errors).toEqual([]);
});

test("a deep link to a track page renders the track", async ({ page }) => {
  const errors = collectErrors(page);
  await mocks(page);
  await page.goto("/track/night-drive");
  await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
  await settled(page);
  expect(errors).toEqual([]);
});

test("a deep link to an admin page renders it for an admin", async ({ page }) => {
  const errors = collectErrors(page);
  await mocks(page);
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto("/platform/moderation");
  await expect(page.getByRole("heading", { level: 1, name: "Moderation" })).toBeVisible();
  await settled(page);
  expect(errors).toEqual([]);
});
