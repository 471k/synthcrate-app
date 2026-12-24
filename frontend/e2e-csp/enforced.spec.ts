import { test as base, expect, type Page, type Route } from "@playwright/test";
import {
  ADMIN_TOKEN, ARTIST_ID, CREATOR_TOKEN, GOOGLE_ACCOUNT, LANDING, LISTENER_TOKEN, artistFixture, loginAs, mockApiFallback, mockMyAccount,
} from "../e2e/helpers";

// CE5 (D21): the app under the ENFORCED policy (playwright.csp.config.ts serves the production build behind nginx with
// the committed report-only policy switched to enforcing). Every test fails on a Content-Security-Policy violation that
// isn't on ALLOWED below. API and third-party hosts are answered by page.route; the policy is still applied first, so a
// request the policy refuses never reaches its route.

interface Violation { source: "event" | "console"; text: string }

/** Violations the enforced policy may still raise, each with its reason. Keep it short; every entry is a known gap. */
const ALLOWED: { pattern: RegExp; reason: string }[] = [
  {
    // The simplified email preview: when no preview link can be made (no signing key, PD49), NotificationDetailModal
    // falls back to an iframe srcDoc, which inherits the app's policy; email templates use style="" attributes, which
    // style-src (no 'unsafe-inline', PD47) refuses. The normal path (D32) loads the preview through a signed link with
    // its own policy and raises nothing. Chrome words it "Refused to apply inline style because it violates ..." or
    // "Applying inline style violates ...".
    pattern: /(Refused to apply|Applying) inline style .*violates the following Content Security Policy directive/,
    reason: "simplified email preview, fallback only (no preview link key)",
  },
];

interface Csp {
  /** Lets this test raise one ALLOWED entry (an entry never applies to every page). */
  allow: (pattern: RegExp) => void;
}

// Automatic for every test: collects violations while the test runs and fails it, after the test body, on any that
// this test didn't allow.
const test = base.extend<{ csp: Csp }>({
  csp: [async ({ page }, use) => {
    const found: Violation[] = [];
    const allowed: RegExp[] = [];
    await page.exposeFunction("__cspViolation", (text: string) => found.push({ source: "event", text }));
    await page.addInitScript(() => {
      document.addEventListener("securitypolicyviolation", (e) => {
        (window as unknown as { __cspViolation: (t: string) => void }).__cspViolation(
          `${e.effectiveDirective} ${e.blockedURI || "inline"} ${e.disposition} at ${location.pathname}`);
      });
    });
    // The console also carries violations from frames that run no script (the sandboxed email preview).
    page.on("console", (msg) => {
      if (msg.type() === "error" && /Content Security Policy/.test(msg.text())) found.push({ source: "console", text: msg.text() });
    });
    await use({ allow: (pattern) => { allowed.push(pattern); } });
    const unexpected = found.filter((v) => !allowed.some((p) => p.test(v.text)));
    expect(unexpected.map((v) => `${v.source}: ${v.text}`), "CSP violations not on the allowlist").toEqual([]);
  }, { auto: true }],
});

const NOW = "2026-12-03T10:00:00Z";
const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==", "base64");
const json = (b: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(b) });
// CSP_IMAGE_ORIGINS and CSP_UPLOAD_ORIGINS in serve.mjs: the image host and the presigned-upload wildcard.
const COVER = "https://cdn.example.com/images/releases/r1/cover/c.jpg";
const UPLOAD = "https://acct.r2.cloudflarestorage.com/bucket/put";

const TRACKS = Array.from({ length: 4 }, (_, i) => ({
  id: `t-${i}`, title: `Piece ${i}`, slug: `piece-${i}`, creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno",
  coverUrl: i % 2 === 0 ? COVER : null,
}));
const CREATOR = {
  id: "artist-001", name: "Maria Silva", slug: "maria-silva", bio: "Ambient pieces made with AI.", profileImageUrl: COVER,
  socialLinks: [], tracks: TRACKS,
  releases: [{ id: "r1", title: "Tidal", slug: "tidal", publishedAt: NOW, trackCount: 4, coverUrl: COVER }],
};
const RELEASE = {
  id: "r1", title: "Tidal", slug: "tidal", creatorName: "Maria Silva", creatorSlug: "maria-silva", publishedAt: NOW, coverUrl: COVER,
  tracks: TRACKS.map((t) => ({ id: t.id, title: t.title, slug: t.slug, durationMs: 200000, generatorName: "Suno" })),
};
const TRACK = {
  id: "t-0", title: "Piece 0", slug: "piece-0", creatorName: "Maria Silva", creatorSlug: "maria-silva", releaseTitle: "Tidal", releaseSlug: "tidal",
  genreName: null, durationMs: 200000, publishedAt: NOW, coverUrl: COVER,
  provenance: { generatorName: "Suno", generatorVersion: "v5", vocalsMode: "Instrumental", humanEditing: [], disclosureText: null,
    summary: "Made with AI: Suno (v5). Fully AI. Instrumental. Not edited or arranged by a person.",
    parts: [
      { part: "Composition", origin: "AiGenerated", toolName: null }, { part: "Lyrics", origin: "NotApplicable", toolName: null },
      { part: "Vocals", origin: "NotApplicable", toolName: null }, { part: "Instrumentation", origin: "AiGenerated", toolName: null },
      { part: "PostProduction", origin: "AiGenerated", toolName: null },
    ],
    classification: "FullyAi" },
  aiDetection: { state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
    instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null },
};
const GSI_STUB = `window.google = { accounts: { id: {
  initialize: function () {},
  renderButton: function (el) { var f = document.createElement("iframe"); f.title = "Sign in with Google"; f.width = "300"; f.height = "40"; el.appendChild(f); },
  prompt: function () {}, disableAutoSelect: function () {}, cancel: function () {}
} } };`;

async function publicMocks(page: Page) {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("https://cdn.example.com/**", (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
  await page.route("https://accounts.google.com/**", (r) => r.fulfill({ status: 200, contentType: "text/javascript", body: GSI_STUB }));
  // SignalR hubs: answered here (no messages), so nothing reaches nginx's unreachable upstream.
  await page.routeWebSocket(/\/hubs\//, () => {});
  await page.route("https://appleid.cdn-apple.com/**", (r) => r.fulfill({ status: 200, contentType: "text/javascript", body: "window.AppleID = { auth: { init: function () {}, signIn: function () { return Promise.reject(new Error('stub')); } } };" }));
  await page.route("**/api/v1/creators/maria-silva", (r) => r.fulfill(json(CREATOR)));
  await page.route("**/api/v1/releases/tidal", (r) => r.fulfill(json(RELEASE)));
  await page.route("**/api/v1/tracks/piece-0", (r) => r.fulfill(json(TRACK)));
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: TRACKS.length })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));
  // D53 (PD85): catalog search.
  await page.route("**/api/v1/search?*", (r) => r.fulfill(json({ type: "all", page: 1,
    tracks: { items: TRACKS, count: TRACKS.length, countCapped: false, hasMore: false },
    releases: { items: [], count: 0, countCapped: false, hasMore: false },
    creators: { items: [], count: 0, countCapped: false, hasMore: false } })));
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({ chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23",
    periodEnd: "2026-11-29", version: 1, computedAt: NOW, nextCursor: null,
    entries: [{ rank: 1, previousRank: null, track: { id: "t-0", title: "Piece 0", slug: "piece-0", creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno" } }] })));
}

const PUBLIC_PAGES: [string, string, RegExp][] = [
  ["home", "/", /./],
  ["Discover", "/discover", /./],
  ["a creator page", "/artist/maria-silva", /Maria Silva/],
  ["a release page", "/release/tidal", /Tidal/],
  ["a track page", "/track/piece-0", /Piece 0/],
  ["the Top 100 chart", "/charts/top-100", /./],
  ["the search page (D53)", "/search?q=piece", /^Search$/],
];

for (const [name, path, heading] of PUBLIC_PAGES) {
  test(`${name} (${path}) runs under the enforced policy`, async ({ page }) => {
    await publicMocks(page);
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1, name: heading }).first()).toBeVisible();
    await page.waitForLoadState("networkidle");
  });
}

test("sign-up (/register) runs under the enforced policy", async ({ page }) => {
  await publicMocks(page);
  await page.goto("/register");
  await expect(page.getByLabel("Email")).toBeVisible();
  await page.waitForLoadState("networkidle");
});

// The manual is a static page under the same location and policy; its script is a file since D21 (an inline one is
// refused). A role tab only opens its guides when that script ran.
test("the user manual's script runs under the enforced policy", async ({ page }) => {
  await page.goto("/user-manual/index.html");
  const guide = page.getByRole("navigation", { name: "Manual navigation" }).getByRole("link", { name: "Play a preview" });
  await expect(guide).toBeHidden();
  await page.getByRole("tab", { name: "Listener" }).click();
  await expect(page.getByRole("tab", { name: "Listener" })).toHaveAttribute("aria-selected", "true");
  await expect(guide).toBeVisible();
});

test("sign-in renders the Google and Apple buttons under the enforced policy", async ({ page }) => {
  await publicMocks(page);
  await page.goto("/login");
  await expect(page.getByTestId("google-signin-button").locator("iframe")).toBeVisible();
  await expect(page.getByRole("button", { name: /Apple/ })).toBeVisible();
  await expect(page.getByText(/Google Sign-In is unavailable/)).toHaveCount(0);
});

// D51 (AS8, spec A8: no policy change): the Account page and its three action pages for an account without a password.
// Each action page loads Google's script when "Confirm with Google" is chosen, as the sign-in page does.
test("the Account page and the passwordless action pages run under the enforced policy, with Google loaded", async ({ page }) => {
  await publicMocks(page);
  await mockMyAccount(page, GOOGLE_ACCOUNT);
  await page.route("**/api/v1/account/reauth/nonce", (r) => r.fulfill(json({ nonce: "csp-nonce", expiresAt: NOW })));
  await page.route("**/api/v1/account/action-links", (r) => r.fulfill({ status: 202, body: "" }));
  await loginAs(page, LISTENER_TOKEN, "lena@example.com", LANDING.listener);

  await page.goto("/account");
  await expect(page.getByRole("heading", { level: 1, name: "Account" })).toBeVisible();
  await expect(page.getByRole("navigation", { name: "Manage your account" }).getByRole("link", { name: /^Set a password/ })).toBeVisible();
  await page.waitForLoadState("networkidle");

  for (const path of ["/account/delete", "/account/change-email", "/account/set-password"]) {
    await page.goto(path);
    await page.getByRole("button", { name: "Confirm with Google" }).click();
    await expect(page.getByTestId("google-signin-button").locator("iframe"), `Google's button on ${path}`).toBeVisible();
    await expect(page.getByText(/Google Sign-In is unavailable/)).toHaveCount(0);
    await page.getByRole("button", { name: "Email me a link instead" }).click();
    await expect(page.getByText("Check your inbox: the link works for 30 minutes.")).toBeVisible();
    // The step the emailed link opens.
    await page.goto(`${path}?confirm=csp-link-token`);
    await expect(page.getByText("You opened the link from your email.")).toBeVisible();
    await page.waitForLoadState("networkidle");
  }
});

test("a creator frames and uploads a profile photo: crop dialog, presigned PUT, image shown", async ({ page }) => {
  let artist = artistFixture();
  let put = false;
  await publicMocks(page);
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (r) => r.fulfill(json(artist)));
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artist)));
  await page.route(`**/api/v1/artists/${ARTIST_ID}/images/photo/upload`, (r) => r.fulfill(json({
    uploadUrl: UPLOAD, uploadId: "0123456789abcdef0123456789abcdef.jpg", contentType: "image/jpeg", expiresAt: NOW, maxBytes: 5 * 1024 * 1024,
  })));
  await page.route(UPLOAD, (r) => { put = true; return r.fulfill({ status: 200, body: "", headers: { "Access-Control-Allow-Origin": "*" } }); });
  await page.route(`**/api/v1/artists/${ARTIST_ID}/images/photo/complete`, (r) => {
    artist = { ...artist, profileImageUrl: COVER };
    return r.fulfill(json(artist));
  });
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto(`/artists/${ARTIST_ID}`);

  const chooser = page.waitForEvent("filechooser");
  await page.getByRole("button", { name: "Upload photo" }).click();
  await (await chooser).setFiles({ name: "me.png", mimeType: "image/png", buffer: PNG });
  const dialog = page.getByRole("dialog", { name: "Frame your profile photo" });
  await expect(dialog.getByRole("img", { name: "The image you picked" })).toBeVisible();
  await dialog.getByRole("button", { name: "Use this crop" }).click();

  await expect(page.getByRole("img", { name: "Your profile photo" })).toHaveAttribute("src", COVER);
  expect(put, "the PUT to the storage wildcard went out").toBe(true);
});

test("a creator uploads an audio file to the presigned storage URL", async ({ page }) => {
  let put = false;
  const track = { id: "t2", releaseId: "r1", title: "Low Tide", slug: "low-tide", status: "Uploaded", genreId: null, publishedAt: null,
    createdAt: NOW, updatedAt: NOW, originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null };
  await publicMocks(page);
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artistFixture())));
  await page.route("**/api/v1/creator/tracks/t2", (r) => r.fulfill(json(track)));
  await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
  await page.route("**/api/v1/creator/tracks/t2/provenance", (r) => r.fulfill(json({ trackId: "t2", provenance: null,
    currentAttestation: { version: 0, text: "Placeholder attestation.", isPlaceholder: true, effectiveFrom: NOW }, attestationIsCurrent: false })));
  await page.route("**/api/v1/creator/tracks/t2/original-upload", (r) => r.fulfill(json({
    uploadUrl: UPLOAD, signedContentType: "application/octet-stream", expiresAt: NOW, maxBytes: 10_000_000, acceptedFormats: ["WAV", "FLAC", "AIFF", "MP3"] })));
  await page.route(UPLOAD, (r: Route) => { put = true; return r.fulfill({ status: 200, body: "", headers: { "Access-Control-Allow-Origin": "*" } }); });
  await page.route("**/api/v1/creator/tracks/t2/original-upload/complete", (r) => r.fulfill(json({ ...track, status: "Processed",
    originalBytes: 12, originalContentType: "audio/wav" })));

  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/creator/tracks/t2");
  await page.getByLabel("Choose an audio file").setInputFiles({ name: "low-tide.wav", mimeType: "audio/wav", buffer: Buffer.from("RIFF....WAVE") });
  await expect.poll(() => put, { message: "the PUT to the storage wildcard went out" }).toBe(true);
});

test("admin Live Traffic draws its map tiles", async ({ page }) => {
  let tiles = 0;
  await publicMocks(page);
  await page.route("https://*.tile.openstreetmap.org/**", (r) => { tiles++; return r.fulfill({ status: 200, contentType: "image/png", body: PNG }); });
  // One located visitor, so the map draws its pin (a Leaflet divIcon) as well as the tiles.
  await page.route("**/api/v1/platform/traffic/live", (r) => r.fulfill(json({ totalActive: 1, guestCount: 1, roleCounts: {}, visitors: [{
    visitorId: "v1", role: null, countryCode: "FR", city: "Paris", latitude: 48.85, longitude: 2.35, deviceType: "Desktop", browser: "Chrome",
    path: "/discover", connectedAt: NOW }] })));
  await page.route("**/api/v1/platform/traffic/history*", (r) => r.fulfill(json({ days: 7, dataPoints: [] })));
  await page.route("**/api/v1/platform/traffic/breakdown*", (r) => r.fulfill(json({ days: 7, topCountries: [], deviceBreakdown: [],
    browserBreakdown: [], topPages: [], topNetworks: [] })));
  await loginAs(page, ADMIN_TOKEN, "admin@synthcrate.test", LANDING.admin);
  await page.goto("/platform/traffic");
  await expect.poll(() => tiles, { message: "map tiles requested" }).toBeGreaterThan(0);
  await expect(page.locator(".leaflet-marker-icon")).toHaveCount(1);
  await page.waitForLoadState("networkidle");
});

// D32 (PD49): the preview as the API serves it (NotificationEndpoints.PreviewContentSecurityPolicy and EP4's headers).
const PREVIEW_CSP = "default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'";
const EMAIL_HTML = "<html><head><style>p{margin:0}</style></head><body><p style=\"color:#0a0\">Night Drive is published.</p>"
  + `<img alt="" src="${COVER}"></body></html>`;

async function notificationMocks(page: Page) {
  await publicMocks(page);
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artistFixture())));
  await page.route("**/api/v1/notifications*", (r) => r.fulfill(json([{
    id: "n1", recipientId: ARTIST_ID, recipientName: "Rafaela Costa", channel: "Email", subject: "Your track is live",
    body: EMAIL_HTML, sentAt: NOW, isSuccess: true, createdAt: NOW,
  }])));
}

test("opening an email notification loads its preview through a signed link, with no violation", async ({ page }) => {
  await notificationMocks(page);
  let linkRequests = 0;
  let previewToken: string | null = null;
  await page.route("**/api/v1/notifications/n1/preview-link", (r) => {
    linkRequests++;
    return r.fulfill(json({ url: "/api/v1/notifications/n1/preview?t=signed.token", expiresAt: NOW }));
  });
  await page.route("**/api/v1/notifications/n1/preview?*", (r) => {
    previewToken = new URL(r.request().url()).searchParams.get("t");
    return r.fulfill({ status: 200, contentType: "text/html; charset=utf-8", body: EMAIL_HTML, headers: {
      "Content-Security-Policy": PREVIEW_CSP, "X-Content-Type-Options": "nosniff", "Cache-Control": "no-store", "Referrer-Policy": "no-referrer" } });
  });
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/notifications");
  await page.getByRole("button", { name: "Open notification: Your track is live" }).click();
  const frame = page.getByTitle("Email preview");
  await expect(frame).toHaveAttribute("src", "/api/v1/notifications/n1/preview?t=signed.token");
  await expect(page.frameLocator('[title="Email preview"]').getByText("Night Drive is published.")).toBeVisible();
  expect(previewToken).toBe("signed.token");
  expect(linkRequests).toBe(1);
  await expect(page.getByText("Showing a simplified preview.")).toHaveCount(0);
});

test("without a preview link key, the simplified preview shows with its note", async ({ page, csp }) => {
  csp.allow(ALLOWED[0].pattern);
  await notificationMocks(page);
  await page.route("**/api/v1/notifications/n1/preview-link", (r) =>
    r.fulfill(json({ status: 503, message: "Email previews aren't available right now." }, 503)));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto("/notifications");
  await page.getByRole("button", { name: "Open notification: Your track is live" }).click();
  await expect(page.getByText("Showing a simplified preview.")).toBeVisible();
  await expect(page.frameLocator('[title="Email body"]').getByText("Night Drive is published.")).toBeVisible();
});

// D60 (PD141): preview audio plays from the audio bucket's presigned host (CSP_MEDIA_ORIGINS in serve.mjs, the R2 S3
// wildcard), and media from any other origin is refused by media-src.
const MEDIA_HOST = "https://acct.r2.cloudflarestorage.com";
function wavClip(seconds: number): Buffer {
  const rate = 8000, n = rate * seconds, b = Buffer.alloc(44 + n * 2);
  b.write("RIFF", 0); b.writeUInt32LE(36 + n * 2, 4); b.write("WAVE", 8); b.write("fmt ", 12); b.writeUInt32LE(16, 16);
  b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(rate, 24); b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32);
  b.writeUInt16LE(16, 34); b.write("data", 36); b.writeUInt32LE(n * 2, 40);
  return b;
}

test("a preview plays from the audio host under the enforced policy", async ({ page }) => {
  await publicMocks(page);
  const withPreview = { ...TRACKS[0], hasPreview: true };
  await page.route("**/api/v1/charts/top-100*", (r) => r.fulfill(json({ chartType: "OverallTop100", genreSlug: null, periodStart: "2026-11-23",
    periodEnd: "2026-11-29", version: 1, computedAt: NOW, nextCursor: null, entries: [{ rank: 1, previousRank: null, track: withPreview }] })));
  await page.route("**/api/v1/tracks/piece-0/preview", (r) => r.fulfill(json({ url: `${MEDIA_HOST}/synthcrate-audio/audio/preview/t/clip.m4a?X-Amz-Signature=x`,
    expiresAt: new Date(Date.now() + 300_000).toISOString(), startMs: 0, durationMs: 20000, trackDurationMs: 200000 })));
  await page.route(`${MEDIA_HOST}/**`, (r) => r.fulfill({ status: 200, contentType: "audio/wav", body: wavClip(20) }));
  await page.goto("/charts/top-100");
  await page.getByRole("button", { name: "Play Piece 0 by Maria Silva" }).click();
  await expect(page.getByRole("region", { name: "Player" })).toBeVisible();
  await expect.poll(() => page.evaluate(() => {
    const a = document.querySelector<HTMLAudioElement>('[data-testid="player-audio"]')!;
    return !a.paused && a.currentTime > 0;
  })).toBe(true);
});

test("media from any other origin is refused (media-src)", async ({ page, csp }) => {
  csp.allow(/media\.example\.org/);
  await publicMocks(page);
  await page.route("https://media.example.org/**", (r) => r.fulfill({ status: 200, contentType: "audio/wav", body: wavClip(1) }));
  await page.goto("/charts/top-100");
  await expect(page.getByRole("heading", { level: 1 }).first()).toBeVisible();
  const refused = await page.evaluate(() => new Promise<string>((resolve) => {
    document.addEventListener("securitypolicyviolation", (e) => resolve(e.effectiveDirective), { once: true });
    const a = document.createElement("audio");
    a.src = "https://media.example.org/clip.wav";
    a.load();
    setTimeout(() => resolve("none"), 3000);
  }));
  expect(refused).toBe("media-src");
});
