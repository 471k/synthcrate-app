import { test, expect, type Page, type Route } from "@playwright/test";
import { ADMIN_TOKEN, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback, mockGenreOptions, v1Parts } from "./helpers";

// Risk-areas P8: the end-to-end flows for upload and publishing, moderation, and quotas, at desktop width and at
// 360 px. Like the rest of this suite they run against the Vite dev server with the API mocked by Playwright routes
// (playwright.config.ts). The mocks below are a small stateful stand-in for the backend, so each flow moves through
// real state changes. The backend half of each flow (sweep, charts, sitemap shards, embed, SEO payload) is covered by
// the integration tests on a real database (PlayEndpointTests, ModerationEndpointTests, SeoEndpointTests).

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-11-28T09:00:00Z";
const QUOTA = { tier: "New", items: [], uploadsPerDayResetsAt: null };
const ATTESTATION = { version: 0, text: "[PLACEHOLDER: Legal wording pending] I made this with the tools named and hold the rights.", isPlaceholder: true, effectiveFrom: NOW };

async function signOut(page: Page) {
  await page.evaluate(() => { localStorage.clear(); sessionStorage.clear(); });
}

// The cookie notice stays up through these flows: since SF8 (D29) the page scrolls clear of it, so the buttons at the
// bottom of a 360 px screen are reachable without acknowledging it first (these flows used to, to avoid the overlap).

for (const viewport of [{ name: "desktop", size: { width: 1280, height: 900 } }, { name: "360 px", size: { width: 360, height: 780 } }]) {
  test.describe(`risk-areas flows at ${viewport.name}`, () => {
    test.use({ viewport: viewport.size });

    test("creator: create, upload (invalid then valid), choose a genre, declare provenance, attest, publish, see the public page and the chart", async ({ page }) => {
      await mockApiFallback(page);
      await mockGenreOptions(page);
      const release = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW };
      let track: Record<string, unknown> | null = null;
      let provenance: Record<string, unknown> | null = null;
      let completes = 0;

      await page.route("**/api/v1/creator/releases*", (r: Route) => r.request().method() === "POST"
        ? r.fulfill(json(release, 201))
        : r.fulfill(json({ items: track ? [{ release, tracks: [track] }] : [{ release, tracks: [] }], totalCount: 1, page: 1, pageSize: 20 })));
      await page.route("**/api/v1/creator/tracks", (r) => {
        track = { id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Uploaded", genreId: null, publishedAt: null,
          createdAt: NOW, updatedAt: NOW, originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null };
        return r.fulfill(json(track, 201));
      });
      await page.route("**/api/v1/creator/tracks/t1", (r) => {
        if (r.request().method() === "PUT") {
          const body = r.request().postDataJSON() as { genreId: string | null; subGenreId: string | null };
          track = { ...track!, genreId: body.genreId, subGenreId: body.subGenreId };
        }
        return r.fulfill(json(track));
      });
      await page.route("**/api/v1/creator/tracks/t1/original-upload", (r) => r.fulfill(json({
        uploadUrl: "https://upload.test/put", signedContentType: "application/octet-stream", expiresAt: NOW, maxBytes: 10_000_000,
        acceptedFormats: ["WAV", "FLAC", "AIFF", "MP3"] })));
      await page.route("https://upload.test/put", (r) => r.fulfill({ status: 200, body: "" }));
      await page.route("**/api/v1/creator/tracks/t1/original-upload/complete", (r) => {
        completes++;
        if (completes === 1) return r.fulfill(json({ message: "That file isn't WAV, FLAC, AIFF or MP3, so it was not kept. Upload an audio file." }, 422));
        track = { ...track!, status: "Processed", originalBytes: 2_400_000, originalContentType: "audio/flac" };
        return r.fulfill(json(track));
      });
      await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
      await page.route("**/api/v1/creator/tracks/t1/provenance", async (r) => {
        if (r.request().method() === "PUT") {
          const body = r.request().postDataJSON() as Record<string, unknown>;
          provenance = { generatorId: "g1", generatorName: "Suno", generatorVersion: body.generatorVersion, otherGeneratorName: null,
            vocalsMode: "Instrumental", humanEditing: [], disclosureText: null, attestationVersion: 0, attestedAt: NOW, isComplete: true,
            parts: body.parts, classification: "FullyAi", generatorPlan: body.generatorPlan, downloadChannel: body.downloadChannel };
        }
        return r.fulfill(json({ trackId: "t1", provenance, currentAttestation: ATTESTATION, attestationIsCurrent: provenance !== null }));
      });
      await page.route("**/api/v1/creator/tracks/t1/publish", (r) => {
        track = { ...track!, status: "Published", publishedAt: NOW };
        return r.fulfill(json(track));
      });
      await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json({ trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0,
        filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0, notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null })));
      await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json(QUOTA)));
      await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json({ id: "t1", title: "Night Drive", slug: "night-drive",
        creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null,
        durationMs: 185000, publishedAt: NOW, provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "Instrumental", humanEditing: [],
          disclosureText: null, summary: "Made with AI: Suno (v5). Fully AI. Instrumental. Not edited or arranged by a person.",
          parts: v1Parts("Instrumental"), classification: "FullyAi" },
        aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null } })));
      await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({ chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23",
        periodEnd: "2026-11-29", version: 1, computedAt: NOW, nextCursor: null,
        entries: [{ rank: 1, previousRank: null, track: { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", generatorName: "Suno" } }] })));

      await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
      await page.goto("/creator/tracks");
      await page.getByLabel("Release title").fill("Night Drive EP");
      await page.getByRole("button", { name: "Create release" }).click();
      await page.getByLabel("New track title").fill("Night Drive");
      await page.getByRole("button", { name: "Add track" }).click();
      // SF2 (D29): the row's visible "Upload audio" action is the way in (the title still links too).
      await page.getByRole("link", { name: "Upload audio for Night Drive" }).click();
      await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();

      // An invalid file is refused with a plain message; a valid one is accepted.
      await page.getByLabel("Choose an audio file").setInputFiles({ name: "notes.txt", mimeType: "text/plain", buffer: Buffer.from("not audio") });
      await expect(page.getByRole("alert").filter({ hasText: "isn't WAV, FLAC, AIFF or MP3" })).toBeVisible();
      await page.getByLabel("Choose an audio file").setInputFiles({ name: "night-drive.flac", mimeType: "audio/flac", buffer: Buffer.from("fLaC....") });
      await expect(page.getByText("audio/flac")).toBeVisible();

      // D50: a genre is needed to publish; the sub-genre is optional.
      await page.getByLabel("Genre", { exact: true }).selectOption({ label: "House" });
      await page.getByRole("button", { name: "Save genre" }).click();
      await expect(page.getByText("Genre saved.")).toBeAttached();

      // Provenance and attestation, then publish.
      await page.getByLabel("AI generator").selectOption("g1");
      await page.getByLabel("Version").fill("v5");
      await page.getByLabel("Plan").fill("Pro");
      await page.getByLabel("Where you downloaded it").selectOption("GeneratorWebsite");
      // D31: an instrumental, declared per part.
      await page.getByLabel("Composition (melody, chords, structure)").selectOption("AiGenerated");
      await page.getByLabel("Lyrics").selectOption("NotApplicable");
      await page.getByLabel("Vocals", { exact: true }).selectOption("NotApplicable");
      await page.getByLabel("Instruments", { exact: true }).selectOption("AiGenerated");
      await page.getByLabel("Mixing and mastering").selectOption("AiGenerated");
      await page.locator("#prov-attest").check();
      await page.getByRole("button", { name: "Save provenance" }).click();
      await page.getByRole("button", { name: "Publish track" }).click();
      await page.getByRole("link", { name: "View the public page" }).click();

      await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
      await expect(page.getByText("Made with AI: Suno").first()).toBeVisible();

      // Plays are counted by the server (no player UI exists yet); the chart shows what qualified, and says that
      // anonymous and embedded plays don't count while the F7 switches are off.
      await page.goto("/charts/top-100");
      await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();
      await expect(page.getByText(/neither do plays by visitors who aren't signed in or plays in embedded players/)).toBeVisible();
    });

    test("moderation: report, take down with confirmation (410), creator notice and appeal, admin upholds, content restored", async ({ page }) => {
      await mockApiFallback(page);
      let status: "Published" | "TakenDown" = "Published";
      let reported = false;
      let appealed = false;
      const reports: unknown[] = [];
      const decisions: unknown[] = [];
      const statement = { decisionId: "d1", decidedAt: NOW, targetType: "Track", targetId: "t1", targetTitle: "Night Drive", action: "TakeDown",
        groundCode: "RightsInfringement", groundText: "[PLACEHOLDER: Legal wording pending] Infringement of someone else's rights in the work.",
        factsAndCircumstances: "The reporter showed an earlier release.", basedOnNotice: true, automatedMeans: false, territorialScope: "global",
        redressInfo: "[PLACEHOLDER: Legal wording pending] You can appeal this decision within 30 days.", appealWindowDays: 30 };
      const publicTrack = { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa",
        releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: null, durationMs: 185000, publishedAt: NOW, provenance: null,
        aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null } };

      await page.route("**/api/v1/tracks/night-drive", (r) => status === "TakenDown"
        ? r.fulfill(json({ status: 410, message: "This content was removed." }, 410))
        : r.fulfill(json(publicTrack)));
      await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({ chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23",
        periodEnd: "2026-11-29", version: 1, computedAt: NOW, nextCursor: null,
        entries: status === "TakenDown" ? [] : [{ rank: 1, previousRank: null, track: { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", generatorName: null } }] })));
      await page.route("**/api/v1/reports", async (r) => { reports.push(r.request().postDataJSON()); reported = true; return r.fulfill({ status: 202, body: "" }); });
      await page.route("**/api/v1/platform/moderation/reports?*", (r) => r.fulfill(json({
        items: reported && decisions.length === 0 ? [{ id: "rep1", targetType: "Track", targetId: "t1", targetTitle: "Night Drive", reason: "RightsClaim",
          status: "Open", priority: "High", assignedAdminId: null, isAnonymous: true, createdAt: NOW }] : [], totalCount: reported ? 1 : 0, page: 1, pageSize: 25 })));
      await page.route("**/api/v1/platform/moderation/reports/rep1", (r) => r.fulfill(json({ id: "rep1", reason: "RightsClaim", status: "Open",
        priority: "High", assignedAdminId: null, reporterUserId: null, reporterName: "Rights Holder", reporterEmail: "rh@test.local", goodFaithConfirmed: true,
        explanationText: "This is my recording.", claimedWorkUrl: "https://example.org/original", impersonatedPartyName: null, createdAt: NOW,
        reporterNotifiedAt: null, target: { type: "Track", id: "t1", title: "Night Drive", status, creatorArtistId: "a1", creatorName: "Rafaela Costa",
          publicPath: "/track/night-drive" }, otherOpenReportsOnTarget: 0, notes: [], decisions: [] })));
      await page.route("**/api/v1/platform/moderation/reports/rep1/decisions", (r) => {
        decisions.push(r.request().postDataJSON());
        status = "TakenDown";
        return r.fulfill(json({ id: "d1" }, 201));
      });
      await page.route("**/api/v1/creator/moderation", (r) => r.fulfill(json(decisions.length ? [{ decisionId: "d1", action: "TakeDown", decidedAt: NOW,
        statement, canAppeal: !appealed, appealDeadline: "2026-12-28T09:00:00Z", appealStatus: appealed ? "Pending" : null, appealOutcomeNote: null }] : [])));
      await page.route("**/api/v1/creator/moderation/d1/appeal", (r) => { appealed = true; return r.fulfill(json({})); });
      await page.route("**/api/v1/platform/moderation/appeals*", (r) => r.fulfill(json(appealed && status === "TakenDown" ? [{ id: "ap1",
        decisionId: "d1", appealText: "I made it in 2025; session files linked.", appealedByUserId: "user-id-creator", appealedAt: NOW, status: "Pending",
        decidedAt: null, outcomeNote: null, decision: { id: "d1", reportId: "rep1", targetType: "Track", targetId: "t1", action: "TakeDown",
          groundCode: "RightsInfringement", countsAsStrike: true, previousStatus: "Published", decidedByAdminId: "user-id-admin", decidedAt: NOW,
          creatorNotifiedAt: NOW, statement } }] : [])));
      await page.route("**/api/v1/platform/moderation/appeals/ap1/decide", (r) => { status = "Published"; return r.fulfill(json({})); });

      // A visitor reports the track.
      await page.goto("/track/night-drive");
      await page.getByRole("button", { name: "Report" }).click();
      const dialog = page.getByRole("dialog");
      await dialog.getByLabel(/what is wrong/i).selectOption("RightsClaim");
      await dialog.getByLabel("Details").fill("This is my recording.");
      await dialog.getByLabel("Your name").fill("Rights Holder");
      await dialog.getByLabel("Your email").fill("rh@test.local");
      await dialog.getByLabel(/good faith/i).check();
      await dialog.getByRole("button", { name: "Send report" }).click();
      await expect(page.getByText("Thanks, your report was sent.")).toBeVisible();
      expect(reports).toHaveLength(1);

      // An admin takes it down, after confirming.
      await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
      await page.goto("/platform/moderation");
      await page.getByRole("button", { name: /night drive/i }).click();
      const drawer = page.getByRole("dialog");
      await drawer.getByLabel("Action").selectOption("TakeDown");
      await drawer.getByLabel("Ground").selectOption("RightsInfringement");
      await drawer.getByLabel(/facts and circumstances/i).fill("The reporter showed an earlier release.");
      await drawer.getByRole("button", { name: "Record decision" }).click();
      await page.getByRole("alertdialog").getByRole("button", { name: "Take down" }).click();
      await expect.poll(() => decisions.length).toBe(1);

      // The public page answers that it was removed, and the chart no longer lists it.
      await signOut(page);
      await page.goto("/track/night-drive");
      await expect(page.getByRole("heading", { name: "This track was removed" })).toBeVisible();
      await page.goto("/charts/top-100");
      await expect(page.getByText(/No tracks have charted yet this week/)).toBeVisible();

      // The creator reads the notice and appeals.
      await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
      await page.goto("/creator/moderation");
      await expect(page.getByText("The reporter showed an earlier release.")).toBeVisible();
      await page.getByLabel("Appeal this decision").fill("I made it in 2025; session files linked.");
      await page.getByRole("button", { name: "Send appeal" }).click();
      await expect(page.getByText(/appeal sent: waiting for a review/i)).toBeVisible();

      // The admin upholds it, after confirming, and the track is public again.
      await signOut(page);
      await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
      await page.goto("/platform/moderation");
      await page.getByRole("tab", { name: "Appeals" }).click();
      await page.getByRole("button", { name: "Uphold and restore" }).click();
      await page.getByRole("alertdialog").getByRole("button", { name: "Uphold" }).click();
      await expect.poll(() => status).toBe("Published");
      await signOut(page);
      await page.goto("/track/night-drive");
      await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
    });

    test("quota: past the daily upload limit the creator reads a plain-language message", async ({ page }) => {
      await mockApiFallback(page);
      const track = { id: "t2", releaseId: "r1", title: "Low Tide", slug: "low-tide", status: "Uploaded", genreId: null, publishedAt: null,
        createdAt: NOW, updatedAt: NOW, originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null };
      await page.route("**/api/v1/creator/tracks/t2", (r) => r.fulfill(json(track)));
      await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json(QUOTA)));
      await page.route("**/api/v1/creator/tracks/t2/provenance", (r) => r.fulfill(json({ trackId: "t2", provenance: null, currentAttestation: ATTESTATION, attestationIsCurrent: false })));
      await page.route("**/api/v1/creator/tracks/t2/original-upload", (r) => r.fulfill({ status: 429, contentType: "application/json", headers: { "Retry-After": "3600" },
        body: JSON.stringify({ status: 429, code: "QUOTA_EXCEEDED", message: "You've reached today's limit of 5 uploads. You can upload again in about an hour." }) }));

      await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
      await page.goto("/creator/tracks/t2");
      await page.getByLabel("Choose an audio file").setInputFiles({ name: "low-tide.wav", mimeType: "audio/wav", buffer: Buffer.from("RIFF....WAVE") });
      await expect(page.getByRole("alert").filter({ hasText: "today's limit of 5 uploads" })).toBeVisible();
    });
  });
}
