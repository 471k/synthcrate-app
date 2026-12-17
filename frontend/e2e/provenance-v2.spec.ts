import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { CREATOR_TOKEN, LANDING, loginAs, mockApiFallback, mockGenreOptions } from "./helpers";

// Provenance v2 (D31 P4): a creator declares how each part was made, sees the label live, saves and publishes; the
// public track page then shows the label and the five parts. Both pages are scanned with axe (WCAG 2.1 AA) in each
// colour scheme (the playwright projects). The API is mocked by a small stateful stand-in, as in the rest of the suite.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-12-03T09:00:00Z";
const ATTESTATION = { version: 0, text: "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.", isPlaceholder: true, effectiveFrom: NOW };
const NOT_SCANNED = { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null };

async function scan(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

test("creator declares each part, sees the label, publishes, and the track page shows the label and parts", async ({ page }) => {
  await mockApiFallback(page);
  await mockGenreOptions(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  // D50: the track already has its genre (a genre is needed to publish; choosing one is e2e/track-genre.spec.ts).
  let track: Record<string, unknown> = { id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Processed", genreId: "g-house",
    subGenreId: null, publishedAt: null, createdAt: NOW, updatedAt: NOW, originalBytes: 2_400_000, originalContentType: "audio/flac", failureReason: null,
    inspectionPending: false, publishBlockedReason: null };
  let saved: Record<string, unknown> | null = null;

  await page.route("**/api/v1/creator/tracks/t1", (r) => r.fulfill(json(track)));
  await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json({ trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0,
    filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0, notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null })));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/creator/tracks/t1/provenance", (r) => {
    if (r.request().method() === "PUT") saved = r.request().postDataJSON() as Record<string, unknown>;
    const provenance = saved && { generatorId: "g1", generatorName: "Suno", generatorVersion: saved.generatorVersion, otherGeneratorName: null,
      vocalsMode: "HumanVocals", humanEditing: ["Edited"], disclosureText: null, attestationVersion: 0, attestedAt: NOW, isComplete: true,
      parts: saved.parts, classification: "AiAssisted", generatorPlan: saved.generatorPlan, downloadChannel: saved.downloadChannel };
    return r.fulfill(json({ trackId: "t1", provenance, currentAttestation: ATTESTATION, attestationIsCurrent: saved !== null }));
  });
  await page.route("**/api/v1/creator/tracks/t1/publish", (r) => {
    track = { ...track, status: "Published", publishedAt: NOW };
    return r.fulfill(json(track));
  });
  await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json({ id: "t1", title: "Night Drive", slug: "night-drive",
    creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null,
    durationMs: 185000, publishedAt: NOW, aiDetection: NOT_SCANNED,
    provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "HumanVocals", humanEditing: ["Edited"], disclosureText: null,
      summary: "Made with AI: Suno (v5). AI-assisted. Human vocals. Edited by a person.", parts: saved?.parts ?? [], classification: "AiAssisted" } })));

  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/creator/tracks/t1");
  await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();

  // D58 (PD131): the five-lines preview under the choices: every lane empty (a faint rule) before any choice; axe passes.
  const preview = page.getByTestId("provenance-lines-preview");
  await expect(preview).toBeVisible();
  await expect(preview).toHaveAttribute("aria-hidden", "true");
  await expect(preview.locator('[data-origin="unset"]')).toHaveCount(5);
  await scan(page);

  await page.getByLabel("AI generator").selectOption("g1");
  await page.getByLabel("Version").fill("v5");
  await page.getByLabel("Plan").fill("Pro");
  await page.getByLabel("Where you downloaded it").selectOption("GeneratorApp");
  const parts = page.getByRole("group", { name: "How each part was made" });
  await parts.getByLabel("Composition (melody, chords, structure)").selectOption("AiGenerated");
  await parts.getByLabel("Lyrics").selectOption("Human");
  await parts.getByLabel("Vocals", { exact: true }).selectOption("AiGenerated");
  await parts.getByLabel("Instruments", { exact: true }).selectOption("AiGenerated");
  await parts.getByLabel("Mixing and mastering").selectOption("Human");
  await expect(page.getByText("This track will be labelled Fully AI")).toBeVisible();
  await parts.getByLabel("Vocals", { exact: true }).selectOption("Human");
  await expect(page.getByText("This track will be labelled AI-assisted")).toBeVisible();
  // D58: each lane follows its choice, as listeners will see it.
  await expect(preview.getByTestId("provenance-line")).toHaveCount(5);
  expect(await preview.getByTestId("provenance-line").evaluateAll((els) => els.map((e) => e.getAttribute("data-origin"))))
    .toEqual(["AiGenerated", "Human", "Human", "AiGenerated", "Human"]);
  await parts.getByLabel("Different tool for this part (optional)").first().fill("Stem tool");
  await page.locator("#prov-attest").check();
  await scan(page);

  await page.getByRole("button", { name: "Save provenance" }).click();
  await expect(page.getByText("AI provenance saved.")).toBeAttached();
  expect(saved).toMatchObject({ generatorPlan: "Pro", downloadChannel: "GeneratorApp" });
  expect((saved as unknown as { parts: { part: string; origin: string; toolName: string | null }[] }).parts).toEqual([
    { part: "Composition", origin: "AiGenerated", toolName: "Stem tool" },
    { part: "Lyrics", origin: "Human", toolName: null },
    { part: "Vocals", origin: "Human", toolName: null },
    { part: "Instrumentation", origin: "AiGenerated", toolName: null },
    { part: "PostProduction", origin: "Human", toolName: null },
  ]);

  await page.getByRole("button", { name: "Publish track" }).click();
  await page.getByRole("link", { name: "View the public page" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
  const panel = page.getByRole("region", { name: "How this track was made" });
  await expect(panel.getByText("AI-assisted.")).toBeVisible();
  await expect(panel.getByText("A person made or performed at least one of the music, instruments or vocals.")).toBeVisible();
  await expect(panel.getByRole("definition").filter({ hasText: "Made by AI (Stem tool)" })).toBeVisible();
  await expect(panel.getByRole("term")).toHaveText(["Generator", "Composition", "Lyrics", "Vocals", "Instruments", "Mixing and mastering"]);
  await scan(page);
});
