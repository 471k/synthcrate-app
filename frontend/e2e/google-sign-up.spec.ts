import { test, expect, type Page } from "@playwright/test";
import { LISTENER_TOKEN, mockApiFallback } from "./helpers";

// D68 (SE13): a new person signs up with Google, from the sign-in page (which asks first) and from the listener sign-up
// page, and lands signed in. Google's script is a stub, as in google-sign-in-loading.spec.ts; its button hands the page a
// readable ID token, as Google does.

const json = (b: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(b) });
const b64url = (value: object) => Buffer.from(JSON.stringify(value)).toString("base64url");
const ID_TOKEN = `${b64url({ alg: "RS256" })}.${b64url({ email: "gia@example.com" })}.sig`;
const GSI_STUB = `(function () {
  var config = null;
  window.google = { accounts: { id: {
    initialize: function (c) { config = c; },
    renderButton: function (el) {
      el.textContent = "";
      var f = document.createElement("iframe"); f.title = "Sign in with Google"; f.width = "300"; f.height = "40"; el.appendChild(f);
      var b = document.createElement("button"); b.type = "button"; b.textContent = "Continue with Google (stub)";
      b.style.cssText = "padding:8px 12px;background:#fff;color:#111;border:1px solid #111";
      b.addEventListener("click", function () { config.callback({ credential: "${ID_TOKEN}", select_by: "btn", client_id: "stub" }); });
      el.appendChild(b);
    },
    prompt: function () {}, disableAutoSelect: function () {}, cancel: function () {}
  } } };
})();`;

/** An API without an account for this person until they register. Returns the registrations it received. */
async function newPerson(page: Page): Promise<unknown[]> {
  const registered: unknown[] = [];
  await page.addInitScript(() => { if (window.top === window) localStorage.setItem("cookie-consent", "accepted"); });
  await mockApiFallback(page);
  await page.route("https://accounts.google.com/**", (r) => r.fulfill({ status: 200, contentType: "text/javascript", body: GSI_STUB }));
  await page.route("**/api/v1/auth/oauth/login", (r) =>
    registered.length > 0
      ? r.fulfill(json({ accessToken: LISTENER_TOKEN, refreshToken: "refresh-1", tokenType: "Bearer" }))
      : r.fulfill(json({ status: 422, code: "NO_ACCOUNT", message: "No account found with this email. Please register first." }, 422)));
  await page.route("**/api/v1/auth/oauth/register", (r) => {
    registered.push(r.request().postDataJSON());
    return r.fulfill({ status: 204, body: "" });
  });
  return registered;
}

const signedIn = (page: Page) => page.evaluate(() => localStorage.getItem("auth_refresh_token"));
const googleButton = (page: Page) => page.getByRole("button", { name: "Continue with Google (stub)" });

test("from the sign-in page: it asks, then creates the account and signs in", async ({ page }) => {
  const registered = await newPerson(page);
  await page.goto("/login");
  await googleButton(page).click();

  const question = page.getByRole("region", { name: "There is no SynthCrate account for gia@example.com yet. Create a listener account?" });
  await expect(question).toBeVisible();
  expect(registered).toEqual([]);
  await question.getByRole("button", { name: "Cancel" }).click();
  await expect(question).toHaveCount(0);
  expect(await signedIn(page)).toBeNull();

  await googleButton(page).click();
  await question.getByRole("button", { name: "Create account" }).click();
  await expect(page).toHaveURL(/\/discover/);
  expect(registered).toEqual([{ provider: "google", idToken: ID_TOKEN, role: "listener" }]);
  expect(await signedIn(page)).toBe("refresh-1");
});

test("from the listener sign-up page: the button is the request", async ({ page }) => {
  const registered = await newPerson(page);
  await page.goto("/register");
  await googleButton(page).click();

  await expect(page).toHaveURL(/\/discover/);
  expect(registered).toEqual([{ provider: "google", idToken: ID_TOKEN, role: "listener" }]);
  expect(await signedIn(page)).toBe("refresh-1");
});
