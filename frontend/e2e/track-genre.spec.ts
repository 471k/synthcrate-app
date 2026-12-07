import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { CREATOR_TOKEN, GENRE_OPTIONS, LANDING, loginAs, mockApiFallback, mockGenreOptions, v1Parts } from "./helpers";

// D50 (genres, families and sub-genres): a creator chooses a genre and a sub-genre on the track's page, can't publish
// without a genre (GS6), and after publishing can't change what is filled (GS7b). The published track then shows its
// genre in Discover's rows and on the genre page. A track published before the rule has a "Choose a genre" link on My
// Tracks that lands on the genre field (GS8). The API is mocked by a small stateful stand-in, as in the rest of the suite;
// the rules themselves are proved against a real database in GenreEndpointTests.

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-12-07T09:00:00Z";
const ATTESTATION = { version: 0, text: "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.", isPlaceholder: true, effectiveFrom: NOW };
const PROVENANCE = { generatorId: "g1", generatorName: "Suno", generatorVersion: "v5", otherGeneratorName: null, vocalsMode: "Instrumental",
  humanEditing: [], disclosureText: null, attestationVersion: 0, attestedAt: NOW, isComplete: true, parts: v1Parts("Instrumental"),
  classification: "FullyAi", generatorPlan: "Pro", downloadChannel: "GeneratorWebsite" };
const STATS = { trackId: "t1", qualifiedPlays: 0, chartEligiblePlays: 0, filteredAsAutomated: 0, duplicates: 0, ownPlays: 0, belowThreshold: 0,
  notCountedTowardCharts: 0, whileNotVisible: 0, firstDay: null, lastDay: null };
const RELEASE = { id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Published", publishedAt: NOW, createdAt: NOW, updatedAt: NOW,
  coverUrl: null, deleteBlockedReason: null };

type Track = Record<string, unknown> & { genreId: string | null; subGenreId: string | null; status: string; publishedAt: string | null };

function draftTrack(overrides: Partial<Track> = {}): Track {
  return { id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Processed", genreId: null, subGenreId: null,
    publishedAt: null, createdAt: NOW, updatedAt: NOW, originalBytes: 2_400_000, originalContentType: "audio/flac", failureReason: null,
    inspectionPending: false, publishBlockedReason: null, deleteBlockedReason: null, ...overrides };
}

/** The creator's side of the API for one track; `state.track` moves as the page saves and publishes. */
async function creatorMocks(page: Page, state: { track: Track; puts: unknown[] }) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockGenreOptions(page);
  await page.route("**/api/v1/creator/tracks/t1", (r) => {
    if (r.request().method() === "PUT") {
      const body = r.request().postDataJSON() as { title: string; genreId: string | null; subGenreId: string | null };
      state.puts.push(body);
      state.track = { ...state.track, title: body.title, genreId: body.genreId, subGenreId: body.subGenreId };
    }
    return r.fulfill(json(state.track));
  });
  await page.route("**/api/v1/creator/tracks/t1/stats", (r) => r.fulfill(json(STATS)));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/creator/tracks/t1/provenance", (r) => r.fulfill(json({ trackId: "t1", provenance: PROVENANCE,
    currentAttestation: ATTESTATION, attestationIsCurrent: true })));
  await page.route("**/api/v1/creator/tracks/t1/publish", (r) => {
    state.track = { ...state.track, status: "Published", publishedAt: NOW };
    return r.fulfill(json(state.track));
  });
  await page.route("**/api/v1/creator/releases*", (r) => r.fulfill(json({ items: [{ release: RELEASE, tracks: [state.track] }], totalCount: 1, page: 1, pageSize: 20 })));
}

async function scan(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

test("a creator chooses House and Deep House, publishes, and the track shows its genre on Discover and the genre page", async ({ page }) => {
  const state = { track: draftTrack(), puts: [] as unknown[] };
  await creatorMocks(page, state);
  const row = { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", generatorName: "Suno",
    coverUrl: null, durationMs: 185000, publishedAt: NOW, genreName: "House", genreSlug: "house", vocalsMode: "Instrumental", aiClassification: "FullyAi" };
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [row], page: 1, pageSize: 20, totalCount: 1 })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [] })));
  await page.route("**/api/v1/genres/house*", (r) => r.fulfill(json({ id: "g-house", name: "House", slug: "house", tracks: [row],
    subGenres: [{ name: "Deep House", slug: "house-deep-house", visibleTrackCount: 1 }] })));

  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/creator/tracks/t1");
  await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();

  // No genre yet: Publish explains itself and does nothing.
  const publish = page.getByRole("button", { name: "Publish track" });
  await expect(publish).toHaveAttribute("aria-disabled", "true");
  await expect(publish).toHaveAccessibleDescription(/Choose a genre to publish\./);
  const genre = page.getByLabel("Genre", { exact: true });
  await expect(genre.locator("option")).toHaveText(["Choose a genre", ...GENRE_OPTIONS.items.map((g) => g.name)]);
  await expect(page.getByLabel("Sub-genre")).toHaveCount(0);
  await scan(page);

  // The sub-genre belongs to the chosen genre and appears with it.
  await genre.selectOption({ label: "House" });
  const subGenre = page.getByLabel("Sub-genre");
  await expect(subGenre.locator("option")).toHaveText(["No sub-genre", "Deep House", "Tech House"]);
  await subGenre.selectOption({ label: "Deep House" });
  await page.getByRole("button", { name: "Save genre" }).click();
  await expect(page.getByText("Genre saved.")).toBeAttached();
  expect(state.puts).toEqual([{ title: "Night Drive", genreId: "g-house", subGenreId: "sg-deep-house" }]);
  await expect(publish).not.toHaveAttribute("aria-disabled", "true");
  await scan(page);

  // Published: what is filled is fixed for the creator, with the way to change it.
  await publish.click();
  await expect(page.getByRole("link", { name: "View the public page" })).toBeVisible();
  await expect(genre).toBeDisabled();
  await expect(genre).toHaveValue("g-house");
  await expect(subGenre).toBeDisabled();
  await expect(genre).toHaveAccessibleDescription(/Contact us to change the genre of a published track\./);
  await expect(page.getByRole("button", { name: "Save genre" })).toHaveCount(0);
  await scan(page);

  // Listeners find it by genre: Discover's row and the genre page.
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  const rows = page.getByRole("list", { name: "Tracks" }).locator(":scope > li");
  await expect(rows.first().getByRole("link", { name: "Night Drive" })).toBeVisible();
  await expect(rows.first().getByRole("link", { name: "House" })).toHaveAttribute("href", "/genre/house");
  await page.goto("/genre/house");
  await expect(page.getByRole("heading", { level: 1, name: /House/ })).toBeVisible();
  await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();
});

for (const viewport of [{ name: "desktop", size: { width: 1280, height: 900 } }, { name: "360 px", size: { width: 360, height: 780 } }]) {
  test(`a track published before the rule: My Tracks links to its genre field, and the creator fills it once (${viewport.name})`, async ({ page }) => {
    await page.setViewportSize(viewport.size);
    const state = { track: draftTrack({ status: "Published", publishedAt: NOW }), puts: [] as unknown[] };
    await creatorMocks(page, state);

    await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
    await page.goto("/creator/tracks");
    const reminder = page.getByRole("link", { name: "Choose a genre for Night Drive" });
    await expect(reminder).toHaveText("Choose a genre");
    expect((await reminder.boundingBox())!.height, "a 44 px target").toBeGreaterThanOrEqual(44);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), "no sideways scroll").toBeLessThanOrEqual(0);
    await reminder.click();

    await expect(page).toHaveURL(/\/creator\/tracks\/t1#track-genre$/);
    const genre = page.getByLabel("Genre", { exact: true });
    await expect(genre).toBeFocused();
    await expect(page.getByText("This track has no genre yet. Choose one so listeners can find it by genre.")).toBeVisible();
    await expect(page.getByText(/once you save a genre or a sub-genre here, changing it means contacting us/)).toBeVisible();
    await scan(page);

    await genre.selectOption({ label: "Techno" });
    await page.getByRole("button", { name: "Save genre" }).click();
    await expect(page.getByText("Genre saved.")).toBeAttached();
    expect(state.puts).toEqual([{ title: "Night Drive", genreId: "g-techno", subGenreId: null }]);
    await expect(genre).toBeDisabled();

    // The reminder is gone once the track has a genre.
    await page.goto("/creator/tracks");
    await expect(page.getByRole("link", { name: "Manage Night Drive" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Choose a genre for Night Drive" })).toHaveCount(0);
  });
}

// P5 (GS5): what listeners see. Discover's Genre filter lists the genres that have tracks; a genre page narrows to one
// sub-genre with `?sub=` (noindex,follow, like Discover's filtered views); the track page names genre and sub-genre.
const ROW = { id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa", creatorSlug: "rafaela-costa", generatorName: "Suno",
  coverUrl: null, durationMs: 185000, publishedAt: NOW, genreName: "House", genreSlug: "house", vocalsMode: "Instrumental", aiClassification: "FullyAi" };
const OTHER_ROW = { ...ROW, id: "t2", title: "Glass Rain", slug: "glass-rain" };
const HOUSE_SEO = { title: "House | SynthCrate", description: "The newest House tracks on SynthCrate.", canonical: "https://synthcrate.test/genre/house",
  robots: "index,follow", og: { type: "website", title: "House | SynthCrate", description: "The newest House tracks on SynthCrate.",
    url: "https://synthcrate.test/genre/house", image: "https://synthcrate.test/og-image.png", audio: null },
  jsonLd: "{\"@context\":\"https://schema.org\",\"@type\":\"CollectionPage\",\"name\":\"House\"}", heading: "House", links: [] };

async function listenerMocks(page: Page, requestedSubs: (string | null)[]) {
  await mockApiFallback(page);
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockGenreOptions(page); // House has a visible track, Techno has none.
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "g1", name: "Suno", slug: "suno", isOther: false }])));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [ROW, OTHER_ROW], page: 1, pageSize: 20, totalCount: 2 })));
  await page.route("**/api/v1/public/seo/genre/house", (r) => r.fulfill(json(HOUSE_SEO)));
  await page.route("**/api/v1/genres/house*", (r) => {
    const sub = new URL(r.request().url()).searchParams.get("sub");
    requestedSubs.push(sub);
    return r.fulfill(json({ id: "g-house", name: "House", slug: "house", tracks: sub === "house-deep-house" ? [ROW] : [ROW, OTHER_ROW],
      subGenres: [{ name: "Deep House", slug: "house-deep-house", visibleTrackCount: 1 }, { name: "Tech House", slug: "house-tech-house", visibleTrackCount: 0 }] }));
  });
  await page.route("**/api/v1/tracks/night-drive", (r) => r.fulfill(json({ id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Rafaela Costa",
    creatorSlug: "rafaela-costa", releaseTitle: "Night Drive EP", releaseSlug: "night-drive-ep", genreName: "House", subGenreName: "Deep House",
    durationMs: 185000, publishedAt: NOW, coverUrl: null, provenance: null,
    aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null, instrumentalAiPercent: null,
      partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null } })));
}

const robots = (page: Page) => page.locator('meta[name="robots"]');

test("Discover's Genre filter lists the genres that have tracks, and no sub-genres", async ({ page }) => {
  await listenerMocks(page, []);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto("/discover");
  await expect(page.getByRole("link", { name: "Night Drive" })).toBeVisible();
  await page.getByRole("combobox", { name: "Genre" }).click();
  await expect(page.getByRole("option")).toHaveText(["All", "House"]);
  await page.getByRole("option", { name: "House" }).click();
  await expect(page).toHaveURL(/\/discover\?genre=house$/);
  await expect(page.getByRole("button", { name: "Remove filter Genre: House" })).toBeVisible();
});

for (const viewport of [{ name: "desktop", size: { width: 1280, height: 900 } }, { name: "360 px", size: { width: 360, height: 780 } }]) {
  test(`a genre page narrows to a sub-genre with ?sub=, and the track page names both (${viewport.name})`, async ({ page }) => {
    const requestedSubs: (string | null)[] = [];
    await listenerMocks(page, requestedSubs);
    await page.setViewportSize(viewport.size);
    await page.goto("/genre/house");
    await expect(page.getByRole("heading", { level: 1, name: "House" })).toBeVisible();
    await expect(page.getByRole("list", { name: "Latest House tracks" }).getByRole("link", { name: "Glass Rain" })).toBeVisible();
    await expect(robots(page)).toHaveAttribute("content", "index,follow");

    // Only sub-genres that have tracks are offered.
    const select = page.getByRole("combobox", { name: "Sub-genre" });
    await expect(select).toHaveText("All");
    expect((await select.boundingBox())!.height, "a 44 px target").toBeGreaterThanOrEqual(44);
    await select.click();
    await expect(page.getByRole("option")).toHaveText(["All", "Deep House"]);
    await page.getByRole("option", { name: "Deep House" }).click();

    await expect(page).toHaveURL(/\/genre\/house\?sub=house-deep-house$/);
    const list = page.getByRole("list", { name: "Latest Deep House tracks" });
    await expect(list.getByRole("link", { name: "Night Drive" })).toBeVisible();
    await expect(list.getByRole("link", { name: "Glass Rain" })).toHaveCount(0);
    await expect(select).toHaveText("Deep House");
    await expect(robots(page)).toHaveAttribute("content", "noindex,follow");
    // The heading and the chart link stay the genre's: charts are per genre.
    await expect(page.getByRole("heading", { level: 1, name: "House" })).toBeVisible();
    await expect(page.getByRole("link", { name: /House Top 100/ })).toHaveAttribute("href", "/charts/genre-top-100?genre=house");
    expect(requestedSubs).toEqual([null, "house-deep-house"]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), "no sideways scroll").toBeLessThanOrEqual(0);
    await scan(page);

    // The address alone opens the narrowed view; Back returns to the whole genre.
    await page.reload();
    await expect(page.getByRole("combobox", { name: "Sub-genre" })).toHaveText("Deep House");
    await expect(robots(page)).toHaveAttribute("content", "noindex,follow");
    await scan(page);

    await page.goto("/track/night-drive");
    await expect(page.getByRole("heading", { level: 1, name: "Night Drive" })).toBeVisible();
    await expect(page.getByText("House › Deep House")).toBeVisible();
  });
}
