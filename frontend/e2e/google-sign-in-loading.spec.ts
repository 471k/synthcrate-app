import { test, expect, type Page } from "@playwright/test";
import { mockApiFallback } from "./helpers";

// CE3 (D21): Google Identity Services loads only where the Google button is shown (the sign-in page; grep
// `<OAuthButtons`), no longer from index.html on every page. Google's script is replaced by a small stub that draws an
// iframe, so the test needs no network and no client id.
const GSI_STUB = `window.google = { accounts: { id: {
  initialize: function () {},
  renderButton: function (el) { var f = document.createElement("iframe"); f.title = "Sign in with Google"; f.width = "300"; f.height = "40"; el.appendChild(f); },
  prompt: function () {}, disableAutoSelect: function () {}, cancel: function () {}
} } };`;

async function trackGoogle(page: Page): Promise<string[]> {
  const requests: string[] = [];
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("https://accounts.google.com/**", (route) => {
    requests.push(route.request().url());
    return route.fulfill({ status: 200, contentType: "text/javascript", body: GSI_STUB });
  });
  await page.route("**/api/v1/tracks?*", (r) => r.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ tracks: [], page: 1, pageSize: 20, totalCount: 0 }) }));
  return requests;
}

test("the sign-in page loads Google's script once and renders the Google button", async ({ page }) => {
  const requests = await trackGoogle(page);
  await page.goto("/login");
  await expect(page.getByTestId("google-signin-button").locator("iframe")).toBeVisible();
  expect(requests.filter((u) => u.includes("/gsi/client"))).toHaveLength(1);
  await expect(page.getByText(/Google Sign-In is unavailable/)).toHaveCount(0);
});

test("Discover requests nothing from accounts.google.com", async ({ page }) => {
  const requests = await trackGoogle(page);
  await page.goto("/discover");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await page.waitForLoadState("networkidle");
  expect(requests).toEqual([]);
  expect(await page.locator('script[src*="accounts.google.com"]').count()).toBe(0);
});
