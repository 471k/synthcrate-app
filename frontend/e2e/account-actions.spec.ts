import { test, expect, type Page, type Route } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import {
  GOOGLE_ACCOUNT, LISTENER_TOKEN, PASSWORD_ACCOUNT, mockApiFallback, stubGoogleSignIn, type MockAccount,
} from "./helpers";

// D51 (AS3 to AS8): the Account page, and the account actions for an account without a password (Google sign-up):
// delete, change email and set a password, confirmed with a Google re-sign-in or with a link we email.
//
// Like the rest of this suite, the API is answered by page.route. `accountServer` below is a small stand-in that keeps
// the rules the pages depend on: a nonce and a link each work once, for the action they were issued for, and a
// refused confirmation gets the one generic answer. The "email" is its outbox: the link the mail would carry, read by
// the test the way a person opens it. The real mail, token and endpoint path is covered by the API's integration
// tests (AccountProofEndpointTests, AccountActionEndpointTests).

const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const GENERIC_FAILURE = "We couldn't confirm it's you. Try again.";
const json = (b: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(b) });
const TRACKS = [{
  id: "t-0", title: "Night Drive", slug: "night-drive", creatorName: "Maria Silva", creatorSlug: "maria-silva", generatorName: "Suno",
  coverUrl: null, durationMs: 200000, publishedAt: "2026-11-27T00:00:00Z", genreName: "Ambient", genreSlug: "ambient",
  vocalsMode: "Instrumental", aiClassification: "FullyAi",
}];

type Action = "delete-account" | "change-email" | "set-password";
const ACTION_PATHS: Record<Action, string> = {
  "delete-account": "/account/delete",
  "change-email": "/account/change-email",
  "set-password": "/account/set-password",
};

interface AccountServer {
  account: MockAccount;
  /** The links "emailed" so far, newest last: what the person would open from their inbox. */
  outbox: string[];
  /** Bodies of the account actions that went through, by endpoint. */
  deleted: unknown[];
  emailChanges: unknown[];
  password: string | null;
  isDeleted: boolean;
}

async function accountServer(page: Page, account: MockAccount = GOOGLE_ACCOUNT): Promise<AccountServer> {
  const server: AccountServer = { account, outbox: [], deleted: [], emailChanges: [], password: null, isDeleted: false };
  const nonces = new Map<string, Action>();
  const links = new Map<string, Action>();
  let issued = 0;

  // One use each, and only for the action it was issued for.
  function proofHolds(body: { googleIdToken?: string; confirmationToken?: string }, action: Action): boolean {
    if (body.confirmationToken) {
      const issuedFor = links.get(body.confirmationToken);
      links.delete(body.confirmationToken);
      return issuedFor === action;
    }
    if (body.googleIdToken) {
      const nonce = body.googleIdToken.split(":")[1] ?? "";
      const issuedFor = nonces.get(nonce);
      nonces.delete(nonce);
      return issuedFor === action;
    }
    return false;
  }
  const refuse = (route: Route) => route.fulfill(json({ status: 422, message: GENERIC_FAILURE }, 422));
  const signedIn = (route: Route) => route.fulfill(json({ accessToken: LISTENER_TOKEN, tokenType: "Bearer" }));

  await page.addInitScript(() => { if (window.top === window) localStorage.setItem("cookie-consent", "accepted"); });
  await mockApiFallback(page);
  await stubGoogleSignIn(page);
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: TRACKS, page: 1, pageSize: 20, totalCount: TRACKS.length })));
  await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [{ id: "g1", name: "Ambient", slug: "ambient" }] })));
  await page.route("**/api/v1/ai-generators", (r) => r.fulfill(json([{ id: "a1", name: "Suno", slug: "suno", isOther: false }])));

  await page.route("**/api/v1/account/me", (r) => r.fulfill(json(server.account)));
  await page.route("**/api/v1/auth/oauth/login", (r) =>
    server.isDeleted ? r.fulfill(json({ status: 422, message: "We couldn't sign you in." }, 422)) : signedIn(r));
  await page.route("**/api/v1/auth/login", (r) => {
    const body = r.request().postDataJSON() as { password?: string };
    const ok = !server.isDeleted && server.password !== null && body.password === server.password;
    // 422, as the API answers a wrong password (a business-rule refusal, not a 401).
    return ok ? signedIn(r) : r.fulfill(json({ status: 422, message: "Invalid credentials." }, 422));
  });
  await page.route("**/api/v1/account/reauth/nonce", (r) => {
    const { action } = r.request().postDataJSON() as { action: Action };
    const nonce = `nonce-${++issued}`;
    nonces.set(nonce, action);
    return r.fulfill(json({ nonce, expiresAt: "2026-12-07T10:05:00Z" }));
  });
  await page.route("**/api/v1/account/action-links", (r) => {
    const { action } = r.request().postDataJSON() as { action: Action };
    const token = `link-token-${++issued}`;
    links.set(token, action);
    server.outbox.push(`${ACTION_PATHS[action]}?confirm=${token}`);
    return r.fulfill({ status: 202, body: "" });
  });
  await page.route("**/api/v1/account/delete", (r) => {
    const body = r.request().postDataJSON() as Record<string, string>;
    if (!proofHolds(body, "delete-account")) return refuse(r);
    server.deleted.push(body);
    server.isDeleted = true;
    return r.fulfill({ status: 204, body: "" });
  });
  await page.route("**/api/v1/auth/change-email", (r) => {
    const body = r.request().postDataJSON() as Record<string, string>;
    if (!proofHolds(body, "change-email")) return refuse(r);
    server.emailChanges.push(body);
    return r.fulfill({ status: 204, body: "" });
  });
  await page.route("**/api/v1/account/set-password", (r) => {
    const body = r.request().postDataJSON() as Record<string, string>;
    if (!proofHolds(body, "set-password")) return refuse(r);
    server.password = body.newPassword;
    server.account = { ...server.account, hasPassword: true, signInMethods: ["password", "google"] };
    return r.fulfill({ status: 204, body: "" });
  });
  return server;
}

/** The Account page's own links: the signed-in layout's menu has links with the same names. */
const manage = (page: Page) => page.getByRole("navigation", { name: "Manage your account" });

/** Signs in the way this account does: with Google, on the sign-in page. */
async function signInWithGoogle(page: Page, landing: RegExp = /\/discover/) {
  if (!page.url().includes("/login")) await page.goto("/login");
  await page.getByRole("button", { name: "Continue with Google (stub)" }).click();
  await expect(page).toHaveURL(landing, { timeout: 10_000 });
}

async function expectNoAxeViolations(page: Page, where: string) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  expect(results.violations, `${where}\n` + results.violations.map((v) => `- [${v.id}] ${v.help} (${v.nodes.length})`).join("\n")).toEqual([]);
}

/**
 * On the home page, and staying there. The URL alone is not enough: it was "/" for up to half a second before the account
 * guard's redirect to the sign-in page landed, so a check of the URL mostly passed on that bug.
 */
async function expectSettledOnHome(page: Page) {
  await expect(page).toHaveURL(/\/$/);
  await expect(page.waitForURL(/\/login/, { timeout: 2_000 }), "no redirect to the sign-in page").rejects.toThrow(/Timeout/);
  await expect(page.getByRole("heading", { level: 1, name: "New music made with AI, charted every week." })).toBeVisible();
}

test("a Google account deletes itself with the emailed link, end to end", async ({ page }) => {
  const server = await accountServer(page);
  await signInWithGoogle(page);

  // The Account page: the email, how the account signs in, and Set a password where others have Change password.
  await page.goto("/account");
  await expect(page.getByRole("heading", { level: 1, name: "Account" })).toBeVisible();
  await expect(page.getByText("lena@example.com")).toBeVisible();
  await expect(manage(page).getByRole("link", { name: /^Set a password/ })).toBeVisible();
  await expect(manage(page).getByRole("link", { name: /^Change password/ })).toHaveCount(0);
  await manage(page).getByRole("link", { name: /^Delete account/ }).click();
  await expect(page).toHaveURL(/\/account\/delete$/);

  // No password field: confirm with Google or with a link.
  await expect(page.getByLabel("Your password")).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Confirm with Google" })).toBeVisible();
  await page.getByRole("button", { name: "Email me a link instead" }).click();
  await expect(page.getByText("Check your inbox: the link works for 30 minutes.")).toBeVisible();
  expect(server.outbox).toHaveLength(1);
  expect(server.deleted).toHaveLength(0);

  // Opening the link shows the final step; nothing is deleted before the dialog is confirmed.
  await page.goto(server.outbox[0]);
  await expect(page.getByText("You opened the link from your email.")).toBeVisible();
  await page.getByRole("button", { name: "Delete my account" }).click();
  const dialog = page.getByRole("alertdialog", { name: "Delete your account?" });
  await expect(dialog).toBeVisible();
  expect(server.deleted).toHaveLength(0);
  await dialog.getByRole("button", { name: "Delete permanently" }).click();

  // Signed out, on the home page; the request carried the link's token and nothing else.
  await expectSettledOnHome(page);
  expect(server.deleted).toEqual([{ confirmationToken: server.outbox[0].split("confirm=")[1] }]);
  expect(await page.evaluate(() => localStorage.getItem("auth_token") ?? sessionStorage.getItem("auth_token"))).toBeNull();
});

test("the emailed link, opened signed out, asks to sign in and comes back to the link; it works once", async ({ page }) => {
  const server = await accountServer(page);
  await signInWithGoogle(page);
  await page.goto("/account/change-email");
  await page.getByRole("button", { name: "Email me a link instead" }).click();
  await expect(page.getByText("Check your inbox: the link works for 30 minutes.")).toBeVisible();
  const link = server.outbox[0];

  // Signed out (another browser, a later session): the link sends the person to sign in, then back.
  await page.evaluate(() => { localStorage.removeItem("auth_token"); sessionStorage.removeItem("auth_token"); });
  await page.goto(link);
  await expect(page).toHaveURL(/\/login\?redirect=/);
  await signInWithGoogle(page, /\/account\/change-email\?confirm=/);
  await expect(page.getByText("You opened the link from your email.")).toBeVisible();

  await page.getByLabel("New email address").fill("lena.new@example.com");
  await page.getByRole("button", { name: "Send confirmation link" }).click();
  await expect(page.getByText("We sent a confirmation link to your new email address.")).toBeVisible();
  expect(server.emailChanges).toEqual([{ newEmail: "lena.new@example.com", confirmationToken: link.split("confirm=")[1] }]);

  // The same link a second time: the one generic message, and the first step again.
  await page.goto(link);
  await page.getByLabel("New email address").fill("lena.other@example.com");
  await page.getByRole("button", { name: "Send confirmation link" }).click();
  await expect(page.getByText(GENERIC_FAILURE)).toBeVisible();
  await expect(page.getByRole("button", { name: "Confirm with Google" })).toBeVisible();
  await expect(page).toHaveURL(/\/account\/change-email$/);
  expect(server.emailChanges).toHaveLength(1);
});

test("a Google account deletes itself by confirming with Google", async ({ page }) => {
  const server = await accountServer(page);
  await signInWithGoogle(page);
  await page.goto("/account/delete");

  await page.getByRole("button", { name: "Confirm with Google" }).click();
  // Google's button (the stub draws the iframe and a button that signs in).
  await expect(page.getByTestId("google-signin-button").locator("iframe")).toBeVisible();
  await page.getByRole("button", { name: "Continue with Google (stub)" }).click();
  await expect(page.getByText("Confirmed with Google. Finish within 5 minutes.")).toBeVisible();

  await page.getByRole("button", { name: "Delete my account" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Keep my account" }).click();
  expect(server.deleted).toHaveLength(0);

  await page.getByRole("button", { name: "Delete my account" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Delete permanently" }).click();
  await expectSettledOnHome(page);
  // The ID token carried the nonce the server issued for this action.
  expect(server.deleted).toEqual([{ googleIdToken: "stub-id-token:nonce-1" }]);
});

test("a confirmation for another action is refused with the generic message", async ({ page }) => {
  const server = await accountServer(page);
  await signInWithGoogle(page);
  // A link asked for on the change-email page...
  await page.goto("/account/change-email");
  await page.getByRole("button", { name: "Email me a link instead" }).click();
  await expect(page.getByText("Check your inbox: the link works for 30 minutes.")).toBeVisible();
  const token = server.outbox[0].split("confirm=")[1];

  // ...doesn't delete the account.
  await page.goto(`/account/delete?confirm=${token}`);
  await page.getByRole("button", { name: "Delete my account" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Delete permanently" }).click();
  await expect(page.getByText(GENERIC_FAILURE)).toBeVisible();
  await expect(page).toHaveURL(/\/account\/delete$/);
  expect(server.deleted).toHaveLength(0);
  expect(server.isDeleted).toBe(false);
});

test("a Google account sets a password, then signs in with it", async ({ page }) => {
  const server = await accountServer(page);
  await signInWithGoogle(page);
  await page.goto("/account");
  await manage(page).getByRole("link", { name: /^Set a password/ }).click();
  await expect(page).toHaveURL(/\/account\/set-password$/);

  await page.getByRole("button", { name: "Confirm with Google" }).click();
  await page.getByRole("button", { name: "Continue with Google (stub)" }).click();
  await page.getByLabel("New password", { exact: true }).fill("NewPassword1");
  await page.getByLabel("Confirm new password").fill("NewPassword1");
  await page.getByRole("button", { name: "Set password" }).click();
  await expect(page.getByText(/Your password is set\./)).toBeVisible();
  expect(server.password).toBe("NewPassword1");

  // The Account page now lists both ways in, and offers Change password.
  await page.getByRole("link", { name: "Back to Account" }).click();
  await expect(page.getByText("Email and password")).toBeVisible();
  await expect(manage(page).getByRole("link", { name: /^Change password/ })).toBeVisible();
  await expect(manage(page).getByRole("link", { name: /^Set a password/ })).toHaveCount(0);

  // Sign out, then in with the email and the new password (the mock accepts that password only).
  await page.getByRole("button", { name: /user menu/i }).click();
  await page.getByRole("button", { name: "Log out" }).click();
  await expect(page).toHaveURL(/\/login/);
  await page.getByLabel("Email").fill("lena@example.com");
  await page.getByLabel("Password", { exact: true }).fill("WrongPassword1");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByText("Invalid credentials.")).toBeVisible();
  await expect(page).toHaveURL(/\/login/);
  await page.getByLabel("Password", { exact: true }).fill("NewPassword1");
  await page.getByRole("button", { name: "Sign in" }).click();
  // Signed in, and back on the page the sign-out left (the sign-in page keeps where the person was).
  await expect(page).toHaveURL(/\/account$/, { timeout: 10_000 });
  await expect(page.getByText("Email and password")).toBeVisible();
});

test("an account with a password keeps its password fields on every account page", async ({ page }) => {
  const server = await accountServer(page, PASSWORD_ACCOUNT);
  await signInWithGoogle(page);

  await page.goto("/account");
  await expect(page.getByText("Email and password")).toBeVisible();
  await expect(manage(page).getByRole("link", { name: /^Change password/ })).toBeVisible();

  await page.goto("/account/delete");
  await expect(page.getByLabel("Your password")).toBeVisible();
  await expect(page.getByRole("button", { name: "Confirm with Google" })).toHaveCount(0);

  await page.goto("/account/change-email");
  await expect(page.getByLabel("Current password")).toBeVisible();
  await expect(page.getByRole("button", { name: "Email me a link instead" })).toHaveCount(0);

  await page.goto("/account/set-password");
  await expect(page.getByText("Your account already has a password.")).toBeVisible();
  expect(server.outbox).toHaveLength(0);
});

// axe on the Account page and each action page, in each state a person sees, at a desktop and a phone width.
// One test per width: each runs axe eight times, and both widths in one test sat on the 30 s timeout (PD120).
for (const width of [1280, 360]) {
  test(`the Account page and the action pages pass axe at ${width}`, async ({ page }) => {
    const server = await accountServer(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await signInWithGoogle(page);
    await page.setViewportSize({ width, height: 800 });

    await page.goto("/account");
    await expect(manage(page).getByRole("link", { name: /^Delete account/ })).toBeVisible();
    await expectNoAxeViolations(page, `/account at ${width}`);

    for (const [action, path] of Object.entries(ACTION_PATHS)) {
      // The first step, with Google's button shown and a link sent.
      await page.goto(path);
      await page.getByRole("button", { name: "Confirm with Google" }).click();
      await expect(page.getByTestId("google-signin-button").locator("iframe")).toBeVisible();
      await page.getByRole("button", { name: "Email me a link instead" }).click();
      await expect(page.getByText("Check your inbox: the link works for 30 minutes.")).toBeVisible();
      await expectNoAxeViolations(page, `${path} (${action}), first step, at ${width}`);

      // The step after the link.
      await page.goto(server.outbox[server.outbox.length - 1]);
      await expect(page.getByText("You opened the link from your email.")).toBeVisible();
      await expectNoAxeViolations(page, `${path} (${action}), after the link, at ${width}`);
    }

    // The final dialog on delete.
    await page.goto(server.outbox.filter((link) => link.startsWith(ACTION_PATHS["delete-account"])).at(-1)!);
    await page.getByRole("button", { name: "Delete my account" }).click();
    await expect(page.getByRole("alertdialog")).toBeVisible();
    await expectNoAxeViolations(page, `the delete dialog at ${width}`);
    await page.getByRole("button", { name: "Keep my account" }).click();

    // No sideways scroll on a phone.
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow, `no sideways scroll at ${width}`).toBeLessThanOrEqual(0);
  });
}
