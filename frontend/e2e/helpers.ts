import type { Page } from "@playwright/test";

// Shared JWT/mock helpers for the e2e specs. Rewritten in the extraction (P6, 2026-11-26): tokens carry no tenant
// claim (the global catalog has none), the roles are the renamed ones, and the template's booking mocks went with
// booking.

export const ARTIST_ID = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";

// The decodeToken() utility reads the MS role claim key from the JWT payload.
export const MS_ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

export function makeJwt(role: string, sub: string, email: string): string {
  const header  = Buffer.from(JSON.stringify({ alg: "HS256", typ: "JWT" })).toString("base64");
  const payload = Buffer.from(
    JSON.stringify({
      sub,
      email,
      given_name: email.split("@")[0],
      [MS_ROLE_CLAIM]: role,
      exp: Math.floor(Date.now() / 1000) + 3600,
    }),
  ).toString("base64");
  return `${header}.${payload}.fakesig`;
}

export const LISTENER_TOKEN      = makeJwt("listener", "user-id-listener", "lena@example.com");
export const CREATOR_TOKEN       = makeJwt("creator", "user-id-creator", "rafaela@example.com");
export const LABEL_MANAGER_TOKEN = makeJwt("label_manager", "user-id-label", "label@example.com");
export const ADMIN_TOKEN         = makeJwt("admin", "user-id-admin", "admin@synthcrate.test");

/** Where each role lands after signing in (router.tsx getRoleRedirectPath). */
export const LANDING = {
  listener:      /\/discover/,
  creator:       /\/artists\//,
  label_manager: /\/artists\//,
  admin:         /\/platform/,
} as const;

export async function mockAuthLogin(page: Page, token: string) {
  await page.route("**/api/v1/auth/login", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ accessToken: token, tokenType: "Bearer" }),
    });
  });
}

/**
 * Registers a catch-all fallback for every /api/v1/* call before any page-specific
 * mocks. Playwright runs the most-recently-registered matching route first, so
 * routes registered after this one (the specific per-page mocks) take priority —
 * this only answers whatever a page/layout calls that a test didn't bother mocking
 * explicitly (nav badge counts, secondary widgets, etc.), so pages render into a
 * real, non-loading state instead of hanging on an unmocked fetch.
 *
 * GETs resolve to an empty array — safe for both list endpoints (renders an empty
 * list) and single-object endpoints (optional-chaining reads come back `undefined`,
 * which every component here already treats as "not loaded" rather than crashing).
 * Everything else resolves to an empty object so a mutation call doesn't hang.
 */
export async function mockApiFallback(page: Page) {
  await page.route("**/api/v1/**", async (route) => {
    const method = route.request().method();
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: method === "GET" ? "[]" : "{}",
    });
  });
  // Registered after the catch-all above so it wins. Without it, the generic `[]` reads as "tour not completed" and
  // the full-screen onboarding tour opens over the page, blocking every later click.
  await page.route("**/api/v1/onboarding/tour-status*", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ hasCompletedTour: true }),
    });
  });
  // D64: a chart is an object with `entries`, and on the generic `[]` that name is Array.prototype.entries, a function: the
  // home page would crash on it. An empty chart instead; a test about charts registers its own.
  await page.route("**/api/v1/charts/*", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ chartType: "OverallTop100", genreSlug: null, periodStart: null, periodEnd: null, version: 0, computedAt: null, nextCursor: null, entries: [] }),
    });
  });
  // D51: the account pages read GET account/me and branch on it; the generic `[]` isn't an account. An account with a
  // password is the default; a test about a Google or Apple account registers its own with mockMyAccount.
  await mockMyAccount(page, PASSWORD_ACCOUNT);
  // D68: the Account page lists the devices signed in to the account. This browser only.
  await page.route("**/api/v1/account/sessions", async (route) => {
    const now = new Date().toISOString();
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([{ id: "session-1", device: "Chrome on Windows", signedInAt: now, lastUsedAt: now, isCurrent: true }]),
    });
  });
}

/** The caller's account as GET /api/v1/account/me returns it (D51). */
export interface MockAccount {
  email: string;
  hasPassword: boolean;
  signInMethods: ("password" | "google" | "apple")[];
  emailConfirmed: boolean;
}

export const PASSWORD_ACCOUNT: MockAccount = { email: "lena@example.com", hasPassword: true, signInMethods: ["password"], emailConfirmed: true };
/** Signed up with Google: no password. */
export const GOOGLE_ACCOUNT: MockAccount = { email: "lena@example.com", hasPassword: false, signInMethods: ["google"], emailConfirmed: true };

/** Pass a function when the account changes during the test (a password was set). */
export async function mockMyAccount(page: Page, account: MockAccount | (() => MockAccount)) {
  await page.route("**/api/v1/account/me", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(typeof account === "function" ? account() : account),
    });
  });
}

/**
 * Google Identity Services, replaced by a stub that signs in (D51). It draws the iframe Google's button is and, next
 * to it, a plain button: clicking it hands the page an ID token, as Google does after its popup. The token is the text
 * `stub-id-token:<nonce>`, carrying the nonce the page started Google with (`no-nonce` on the sign-in page), so a mock
 * can check that a confirmation used the nonce it issued.
 */
export const GSI_SIGNING_STUB = `(function () {
  var config = null;
  window.google = { accounts: { id: {
    initialize: function (c) { config = c; },
    renderButton: function (el) {
      el.textContent = "";
      var f = document.createElement("iframe"); f.title = "Sign in with Google"; f.width = "300"; f.height = "40"; el.appendChild(f);
      var b = document.createElement("button"); b.type = "button"; b.textContent = "Continue with Google (stub)";
      b.style.cssText = "margin-left:8px;padding:8px 12px;background:#fff;color:#111;border:1px solid #111";
      b.addEventListener("click", function () {
        config.callback({ credential: "stub-id-token:" + (config.nonce || "no-nonce"), select_by: "btn", client_id: "stub" });
      });
      el.appendChild(b);
    },
    prompt: function () {}, disableAutoSelect: function () {}, cancel: function () {}
  } } };
})();`;

export async function stubGoogleSignIn(page: Page) {
  await page.route("https://accounts.google.com/**", (route) =>
    route.fulfill({ status: 200, contentType: "text/javascript", body: GSI_SIGNING_STUB }));
}

/**
 * The managed genre list as `GET /api/v1/catalog/genres` returns it (D50): families alphabetical, each with its
 * sub-genres. A track page needs it to offer the genre field; without it the catch-all's `[]` reads as "no genres".
 */
export const GENRE_OPTIONS = {
  items: [
    { id: "g-house", name: "House", slug: "house", isActive: true, visibleTrackCount: 1, subGenres: [
      { id: "sg-deep-house", name: "Deep House", slug: "house-deep-house", isActive: true },
      { id: "sg-tech-house", name: "Tech House", slug: "house-tech-house", isActive: true },
    ] },
    { id: "g-techno", name: "Techno", slug: "techno", isActive: true, visibleTrackCount: 0, subGenres: [] },
  ],
};

/** The managed list holding just these genres, each with one visible track: what Discover's Genre filter lists (D50 GS5). */
export function genreOptionsOf(genres: { id: string; name: string; slug: string }[]) {
  return { items: genres.map((g) => ({ ...g, isActive: true, visibleTrackCount: 1, subGenres: [] })) };
}

export async function mockGenreOptions(page: Page, options: unknown = GENRE_OPTIONS) {
  await page.route("**/api/v1/catalog/genres", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(options) });
  });
}

export async function loginAs(page: Page, token: string, email: string, landingUrlPattern: RegExp) {
  const { expect } = await import("@playwright/test");
  await mockAuthLogin(page, token);
  await page.goto("/login");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password", { exact: true }).fill("Password123!");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL(landingUrlPattern, { timeout: 10_000 });
}

/** A creator profile as GET /api/v1/artists/{id} returns it. */
export function artistFixture(overrides: Record<string, unknown> = {}) {
  return {
    id: ARTIST_ID, userId: "user-id-creator", firstName: "Rafaela", lastName: "Costa", email: "rafaela@example.com",
    isActive: true, avatarUrl: null, slug: "rafaela-costa", bio: null, profileImageUrl: null, headerImageUrl: null,
    createdAt: "2026-01-15T10:00:00.000Z", updatedAt: "2026-06-01T10:00:00.000Z",
    ...overrides,
  };
}

/**
 * Provenance v2 (D31): the parts a v1 declaration maps to, as the API's migration maps them (PV6), so a public track
 * fixture's `vocalsMode` / `humanEditing` and its `parts` agree.
 */
export function v1Parts(vocals: "Instrumental" | "SyntheticVocals" | "HumanVocals" | "MixedVocals", editing: ("Edited" | "Arranged")[] = []) {
  const vocalsOrigin = { Instrumental: "NotApplicable", SyntheticVocals: "AiGenerated", HumanVocals: "Human", MixedVocals: "AiAssisted" }[vocals];
  return [
    { part: "Composition", origin: editing.includes("Arranged") ? "AiAssisted" : "AiGenerated", toolName: null },
    { part: "Lyrics", origin: vocals === "Instrumental" ? "NotApplicable" : "AiGenerated", toolName: null },
    { part: "Vocals", origin: vocalsOrigin, toolName: null },
    { part: "Instrumentation", origin: "AiGenerated", toolName: null },
    { part: "PostProduction", origin: editing.includes("Edited") ? "Human" : "AiGenerated", toolName: null },
  ];
}
